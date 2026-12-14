using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Ai;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

public sealed class AiFeatureTests
{
    // ==================== Gemini REST client ====================

    [Fact]
    public async Task Gemini_client_sends_key_in_header_schema_and_inline_pdf_and_reads_model_version()
    {
        var handler = new FakeGeminiHandler { Responder = _ => FakeGeminiHandler.Ok("{\"ok\":true}", "gemini-3.8-flash-002") };
        var client = FakeGeminiHandler.Client(handler);
        var schema = AiJsonSchema();

        var response = await client.GenerateJsonAsync(new GeminiRequest("prompt", schema, [1, 2, 3], "application/pdf"), CancellationToken.None);

        Assert.Equal("{\"ok\":true}", response.Json);
        Assert.Equal("gemini-3.8-flash-002", response.ModelVersion);
        var (request, body) = handler.Calls.Single();
        Assert.Equal("test-key", request.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("key=", request.RequestUri!.ToString());
        Assert.EndsWith($"models/{GeminiOptions.DefaultModel}:generateContent", request.RequestUri!.AbsolutePath);
        using var doc = JsonDocument.Parse(body);
        var config = doc.RootElement.GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.Equal("OBJECT", config.GetProperty("responseSchema").GetProperty("type").GetString());
        var inline = doc.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("inline_data");
        Assert.Equal("application/pdf", inline.GetProperty("mime_type").GetString());
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), inline.GetProperty("data").GetString());
    }

    [Fact]
    public void Gemini_response_parser_skips_thoughts_strips_fences_and_rejects_blocked_or_truncated_answers()
    {
        const string withThought = """
            {"candidates":[{"content":{"parts":[{"text":"thinking...","thought":true},{"text":"```json\n{\"a\":1}\n```"}]},"finishReason":"STOP"}]}
            """;
        var parsed = GeminiClient.ParseResponse(withThought, "m");
        Assert.Equal("{\"a\":1}", parsed.Json);
        Assert.Null(parsed.ModelVersion);

        Assert.Throws<AiUpstreamException>(() => GeminiClient.ParseResponse("""{"promptFeedback":{"blockReason":"SAFETY"}}""", "m"));
        Assert.Throws<AiUpstreamException>(() => GeminiClient.ParseResponse(
            """{"candidates":[{"content":{"parts":[{"text":"{"}]},"finishReason":"MAX_TOKENS"}]}""", "m"));
        Assert.Throws<AiUpstreamException>(() => GeminiClient.ParseResponse("""{"candidates":[]}""", "m"));
    }

    [Fact]
    public async Task Gemini_client_maps_http_errors_and_timeouts_to_upstream_errors_and_missing_key_to_not_configured()
    {
        var failing = new FakeGeminiHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{\"error\":{\"message\":\"quota\"}}") }
        };
        await Assert.ThrowsAsync<AiUpstreamException>(() =>
            FakeGeminiHandler.Client(failing).GenerateJsonAsync(new GeminiRequest("p", AiJsonSchema()), CancellationToken.None));

        var timeout = new FakeGeminiHandler { Responder = _ => throw new TaskCanceledException("timeout") };
        var ex = await Assert.ThrowsAsync<AiUpstreamException>(() =>
            FakeGeminiHandler.Client(timeout).GenerateJsonAsync(new GeminiRequest("p", AiJsonSchema()), CancellationToken.None));
        Assert.Contains("saniye", ex.Message);

        var noKey = new FakeGeminiHandler();
        await Assert.ThrowsAsync<AiNotConfiguredException>(() =>
            FakeGeminiHandler.Client(noKey, apiKey: null).GenerateJsonAsync(new GeminiRequest("p", AiJsonSchema()), CancellationToken.None));
        Assert.Empty(noKey.Calls);
    }

    [Fact]
    public async Task Missing_api_key_returns_503_AI_NOT_CONFIGURED()
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler();
        var controller = Controller(f, handler, f.ResponsibleId, apiKey: null);

        var result = await controller.GenerateImprovementSuggestions(f.ActiveExamId, CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(503, problem.StatusCode);
        var details = Assert.IsType<ProblemDetails>(problem.Value);
        Assert.Equal(ErrorCodes.AiNotConfigured, details.Extensions["code"]);
        Assert.Equal("Yapay zekâ servisi yapılandırılmamış (Gemini:ApiKey).", details.Detail);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Failed_ai_call_is_logged_and_returned_as_502()
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler { Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError) };
        var controller = Controller(f, handler, f.ResponsibleId);

        var result = await controller.GenerateImprovementSuggestions(f.ActiveExamId, CancellationToken.None);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        var log = await f.Db.AiInvocations.SingleAsync();
        Assert.False(log.Succeeded);
        Assert.Equal(f.ResponsibleId, log.UserId);
        Assert.Equal(AiFeatures.ImprovementSuggestions, log.Feature);
        Assert.NotNull(log.ErrorMessage);
    }

    // ==================== Answer-key parsing ====================

    [Fact]
    public void Docx_extractor_keeps_paragraphs_table_cells_images_and_equations()
    {
        using var docx = Docx("""
            <w:p><w:r><w:t>1) Hangisi asal sayıdır?</w:t></w:r></w:p>
            <w:p><w:r><w:t xml:space="preserve">A) 4 </w:t></w:r><w:r><w:t>B) 7</w:t></w:r></w:p>
            <w:p><w:r><w:drawing/></w:r></w:p>
            <w:p><m:oMath><m:r><m:t>x^2+1</m:t></m:r></m:oMath></w:p>
            <w:tbl><w:tr><w:tc><w:p><w:r><w:t>Soru</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Cevap</w:t></w:r></w:p></w:tc></w:tr>
            <w:tr><w:tc><w:p><w:r><w:t>1</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>B</w:t></w:r></w:p></w:tc></w:tr></w:tbl>
            """);

        var text = DocxTextExtractor.Extract(docx);
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();

        Assert.Contains("1) Hangisi asal sayıdır?", lines);
        Assert.Contains("A) 4 B) 7", lines);
        Assert.Contains("[görsel]", lines);
        Assert.Contains(lines, l => l.Contains("[denklem: x^2+1]"));
        Assert.Contains("Soru | Cevap", lines);
        Assert.Contains("1 | B", lines);
    }

    [Fact]
    public async Task Parsing_a_docx_returns_a_normalized_draft_flags_missing_answers_and_saves_nothing()
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler
        {
            Responder = _ => FakeGeminiHandler.Ok("""
                {"questions":[
                  {"number":2,"text":"İkinci soru","options":{"A":"x","B":"y"},"answer":"a, c","points":10,"unreadable":false,"note":null},
                  {"number":1,"text":"Birinci soru","options":{"A":"1","B":"2"},"answer":"b","points":null,"unreadable":false,"note":null},
                  {"number":3,"text":null,"options":{},"answer":null,"points":null,"unreadable":true,"note":"Görsel okunamadı"},
                  {"number":4,"text":"Dördüncü","options":{},"answer":"Z","points":-3,"unreadable":false,"note":null},
                  {"number":1,"text":"tekrar","options":{},"answer":"A","points":null,"unreadable":false,"note":null}
                ]}
                """)
        };
        var controller = Controller(f, handler, f.ResponsibleId);
        using var docx = Docx("<w:p><w:r><w:t>1) Birinci soru</w:t></w:r></w:p>");

        var result = await controller.ParseQuestionFile(f.ActiveExamId, FormFile(docx, "sorular.docx"), CancellationToken.None);

        var draft = Assert.IsType<OkObjectResult>(result.Result).Value as ParseQuestionFileResponse;
        Assert.NotNull(draft);
        Assert.Equal([1, 2, 3, 4], draft!.Questions.Select(q => q.Number));
        Assert.Equal("B", draft.Questions[0].Answer);
        Assert.Equal("A,C", draft.Questions[1].Answer);
        Assert.Contains("çoklu doğru şık kapalı", draft.Questions[1].Note);
        Assert.Equal(10m, draft.Questions[1].Points);
        Assert.Null(draft.Questions[2].Answer);
        Assert.True(draft.Questions[2].Unreadable);
        Assert.Null(draft.Questions[3].Answer);
        Assert.True(draft.Questions[3].Unreadable);
        Assert.Null(draft.Questions[3].Points);
        Assert.Contains(draft.Warnings, w => w.Contains("birden fazla kez"));
        Assert.Contains(draft.Warnings, w => w.Contains("sınav 5 soru"));

        Assert.Contains("<belge>", handler.LastBody);
        Assert.Contains("Asla uydurma", handler.LastBody);
        Assert.Equal(0, await f.Db.ExamQuestions.CountAsync());
        var log = await f.Db.AiInvocations.SingleAsync();
        Assert.True(log.Succeeded);
        Assert.Equal(GeminiOptions.DefaultModel, log.Model);
        Assert.Equal("gemini-3.8-flash-001", log.ModelVersion);
        Assert.Equal(f.ActiveExamId, log.ExamId);
    }

    [Fact]
    public async Task Parsing_a_pdf_sends_it_inline()
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler { Responder = _ => FakeGeminiHandler.Ok("{\"questions\":[]}") };
        var controller = Controller(f, handler, f.ResponsibleId);
        var pdf = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7 test"));

        var result = await controller.ParseQuestionFile(f.ActiveExamId, FormFile(pdf, "sinav.pdf"), CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Contains("\"mime_type\":\"application/pdf\"", handler.LastBody);
    }

    [Theory]
    [InlineData("eski.doc", new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 1, 2 }, ".doc")]
    [InlineData("sahte.pdf", new byte[] { (byte)'P', (byte)'K', 3, 4 }, "PDF veya Word")]
    [InlineData("liste.xlsx", new byte[] { (byte)'P', (byte)'K', 3, 4 }, "PDF veya Word")]
    public async Task Invalid_question_files_are_rejected_without_calling_ai(string name, byte[] bytes, string message)
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler();
        var controller = Controller(f, handler, f.ResponsibleId);

        var result = await controller.ParseQuestionFile(f.ActiveExamId, FormFile(new MemoryStream(bytes), name), CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(400, problem.StatusCode);
        Assert.Contains(message, Assert.IsType<ProblemDetails>(problem.Value).Detail);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Oversized_question_file_is_rejected()
    {
        var f = await OrgFixture.CreateAsync();
        var service = new AiAnswerKeyService(f.Db, Gateway(f, new FakeGeminiHandler(), f.ResponsibleId));

        var result = await service.ParseQuestionFileAsync(f.ActiveExamId, "a.pdf", Stream.Null, AiAnswerKeyService.MaxFileBytes + 1, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("15 MB", result.Error);
    }

    // ==================== Question–outcome mapping ====================

    [Fact]
    public async Task Outcome_mapping_keeps_known_codes_one_primary_and_shares_summing_to_100()
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler
        {
            Responder = _ => FakeGeminiHandler.Ok("""
                {"suggestions":[
                  {"questionNumber":3,"outcomes":[
                    {"code":"ÖÇ2","relation":"Primary","share":60,"rationale":"Ağaç gezinme"},
                    {"code":"ÖÇ3","relation":"Primary","share":30,"rationale":"Karmaşıklık"},
                    {"code":"ÖÇ9","relation":"Secondary","share":10,"rationale":"Yok"}]},
                  {"questionNumber":1,"outcomes":[{"code":"öç1","relation":"Secondary","share":0,"rationale":"Tanım"}]},
                  {"questionNumber":99,"outcomes":[{"code":"ÖÇ1","relation":"Primary","share":100,"rationale":"x"}]}
                ]}
                """)
        };
        var controller = Controller(f, handler, f.ResponsibleId, data: new FakeDataSource());

        var result = await controller.SuggestOutcomeMapping(f.ActiveExamId, new SuggestOutcomeMappingRequest
        {
            Questions = [new() { Number = 1, Text = "Yığın nedir?" }, new() { Number = 3, Text = "Ağacı dolaşın." }]
        }, CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result.Result).Value as SuggestOutcomeMappingResponse;
        Assert.NotNull(response);
        Assert.Equal([1, 3], response!.Suggestions.Select(s => s.QuestionNumber));

        var q1 = response.Suggestions[0].Outcomes.Single();
        Assert.Equal((11, OutcomeRelation.Primary, 100m), (q1.LearningOutcomeId, q1.Relation, q1.Share));

        var q3 = response.Suggestions[1].Outcomes;
        Assert.Equal(["ÖÇ2", "ÖÇ3"], q3.Select(o => o.Code));
        Assert.Equal([OutcomeRelation.Primary, OutcomeRelation.Secondary], q3.Select(o => o.Relation));
        Assert.Equal(100m, q3.Sum(o => o.Share));
        Assert.Equal("Ağaç gezinme", q3[0].Rationale);
        Assert.Contains(response.Warnings, w => w.Contains("ÖÇ9"));
        Assert.Contains(response.Warnings, w => w.Contains("99"));

        Assert.Contains("ÖÇ2: Ağaçları açıklar", handler.LastBody);
        Assert.Contains("S3: Ağacı dolaşın.", handler.LastBody);
    }

    [Fact]
    public async Task Outcome_mapping_without_question_texts_is_rejected()
    {
        var f = await OrgFixture.CreateAsync();
        var handler = new FakeGeminiHandler();
        var controller = Controller(f, handler, f.ResponsibleId, data: new FakeDataSource());

        var result = await controller.SuggestOutcomeMapping(f.ActiveExamId,
            new SuggestOutcomeMappingRequest { Questions = [new() { Number = 1 }] }, CancellationToken.None);

        Assert.Equal(400, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public void Share_distribution_is_integer_and_sums_to_100()
    {
        Assert.Equal([34m, 33m, 33m], AiOutcomeMappingService.DistributeShares([1m, 1m, 1m]));
        Assert.Equal([50m, 50m], AiOutcomeMappingService.DistributeShares([0m, 0m]));
        Assert.Equal([75m, 25m], AiOutcomeMappingService.DistributeShares([0.75m, 0.25m]));
    }

    // ==================== Improvement suggestions ====================

    [Fact]
    public void Validation_drops_suggestions_with_wrong_rates_or_unknown_references()
    {
        var output = new AiImprovementService.ModelOutput
        {
            Suggestions =
            [
                new() { Text = "S2 zor.", Metric = "QuestionSuccessRate", QuestionNumber = 2, CitedRate = 30.5m },
                new() { Text = "S2'de C şıkkı.", Metric = "WrongOptionRate", QuestionNumber = 2, Option = "c", CitedRate = 45m },
                new() { Text = "ÖÇ2 düşük.", Metric = "OutcomeSuccessRate", OutcomeCode = "ÖÇ2", CitedRate = 41m },
                new() { Text = "Yanlış oran.", Metric = "QuestionSuccessRate", QuestionNumber = 2, CitedRate = 50m },
                new() { Text = "0-1 ölçeği.", Metric = "QuestionSuccessRate", QuestionNumber = 2, CitedRate = 0.3m },
                new() { Text = "Olmayan soru.", Metric = "QuestionSuccessRate", QuestionNumber = 9, CitedRate = 30m },
                new() { Text = "Olmayan çıktı.", Metric = "OutcomeSuccessRate", OutcomeCode = "ÖÇ7", CitedRate = 30m },
                new() { Text = "Eşlenmemiş çıktı.", Metric = "OutcomeSuccessRate", OutcomeCode = "ÖÇ3", CitedRate = 0m },
                new() { Text = "Doğru şık yanlış diye.", Metric = "WrongOptionRate", QuestionNumber = 2, Option = "B", CitedRate = 30m },
                new() { Text = "Ölçütsüz.", Metric = "QuestionSuccessRate", OutcomeCode = "ÖÇ2", CitedRate = 41m },
            ]
        };

        var (accepted, rejected) = AiImprovementService.Validate(output, Aggregates());

        Assert.Equal(3, accepted.Count);
        Assert.Equal(7, rejected.Count);
        Assert.All(accepted, s => Assert.Equal(SuggestionStatus.Draft, s.Status));
        Assert.Equal(30m, accepted[0].CitedRate);
        Assert.Equal(("C", 45m), (accepted[1].RelatedOption, accepted[1].CitedRate));
        Assert.Equal((11 + 1, 40.5m), (accepted[2].RelatedOutcomeId!.Value, accepted[2].CitedRate!.Value));
        Assert.Contains(rejected, r => r.Contains("tutarsız"));
    }

    [Fact]
    public async Task Generating_persists_validated_drafts_replaces_old_drafts_and_keeps_reviewed_ones()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.ImprovementSuggestions.AddRange(
            new ImprovementSuggestion { ExamId = f.ActiveExamId, Text = "Eski taslak", Status = SuggestionStatus.Draft },
            new ImprovementSuggestion { ExamId = f.ActiveExamId, Text = "Kabul edilmiş", Status = SuggestionStatus.Accepted });
        await f.Db.SaveChangesAsync();

        var handler = new FakeGeminiHandler
        {
            Responder = _ => FakeGeminiHandler.Ok("""
                {"suggestions":[
                  {"text":"S2'nin başarısı %30; konuya ek süre ayırın.","metric":"QuestionSuccessRate","questionNumber":2,"outcomeCode":"ÖÇ2","option":null,"citedRate":30},
                  {"text":"Uydurma oran.","metric":"OutcomeSuccessRate","questionNumber":null,"outcomeCode":"ÖÇ2","option":null,"citedRate":80}
                ]}
                """)
        };
        var controller = Controller(f, handler, f.ResponsibleId, data: new FakeDataSource());

        var result = await controller.GenerateImprovementSuggestions(f.ActiveExamId, CancellationToken.None);

        var response = Assert.IsType<OkObjectResult>(result.Result).Value as GenerateImprovementSuggestionsResponse;
        Assert.NotNull(response);
        Assert.Equal((1, 1), (response!.Generated, response.RejectedInconsistent));
        Assert.Equal(["Kabul edilmiş", "S2'nin başarısı %30; konuya ek süre ayırın."], response.Suggestions.Select(s => s.Text));
        var draft = response.Suggestions[1];
        Assert.Equal((SuggestionStatus.Draft, 2, 12, "ÖÇ2"), (draft.Status, draft.RelatedQuestionNumber!.Value, draft.RelatedOutcomeId!.Value, draft.RelatedOutcomeCode));
        Assert.StartsWith(GeminiOptions.DefaultModel, draft.Model);
        Assert.Contains("0–100 arası yüzde", handler.LastBody);
    }

    [Fact]
    public async Task Prompt_contains_only_de_identified_aggregates()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.ExamQuestions.Add(new ExamQuestion { ExamId = f.ActiveExamId, QuestionNumber = 1, PointValue = 50, CorrectOptions = "A" });
        await f.Db.SaveChangesAsync();

        var student = new StudentExamDetailDto(7, "203011099", "Ayşe Yılmazoğlu", "A", null, 1, 1, 0, 50, 0, 0, 0, 50, []);
        var analysis = new ExamAnalysisResponse(f.ActiveExamId, f.ActiveOfferingId, "BIL301", "Veri Yapıları", "2026-2027",
            ExamType.Midterm, 100, 2, false, 2, 2, 50, 50, 50, 0, 50, 50, [],
            [
                new QuestionAnalysisDto(1, 50, "A", 2, 0, 0, 100, [new("A", 2, 100, true), new("B", 0, 0, false), new("Boş", 0, 0, false)]),
                new QuestionAnalysisDto(2, 50, "B", 0, 2, 0, 0, [new("A", 2, 100, false), new("B", 0, 0, true), new("Boş", 0, 0, false)])
            ],
            [new LearningOutcomeAnalysisDto(11, "Yığınları açıklar", [1], 100), new LearningOutcomeAnalysisDto(12, "Ağaçları açıklar", [], 0)],
            student, [student]);
        var scoring = PartialFake<IScoringService>.Create(new()
        {
            ["GetLearningOutcomesAsync"] = _ => Task.FromResult(ServiceResult<IReadOnlyList<LearningOutcomeDto>>.Ok(
                [new LearningOutcomeDto(11, "ÖÇ1", 1, "Yığınları açıklar", [1]), new LearningOutcomeDto(12, "ÖÇ2", 2, "Ağaçları açıklar", [])])),
            ["GetExamAnalysisAsync"] = _ => Task.FromResult(ServiceResult<ExamAnalysisResponse>.Ok(analysis))
        });
        var handler = new FakeGeminiHandler { Responder = _ => FakeGeminiHandler.Ok("{\"suggestions\":[]}") };
        var controller = Controller(f, handler, f.ResponsibleId, data: new AiExamDataSource(scoring, f.Db));

        var result = await controller.GenerateImprovementSuggestions(f.ActiveExamId, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        var body = handler.LastBody;
        Assert.DoesNotContain("Ayşe", body);
        Assert.DoesNotContain("Yılmazoğlu", body);
        Assert.DoesNotContain("203011099", body);
        Assert.Contains("ÖÇ1", body);
        // ÖÇ2 has no mapped questions: its 0 % is not a real result and is not sent.
        Assert.DoesNotContain("ÖÇ2", body);
        var log = await f.Db.AiInvocations.SingleAsync();
        Assert.DoesNotContain("Ayşe", log.InputSummary + log.PromptSummary);
    }

    [Fact]
    public async Task Generating_without_an_answer_key_is_rejected()
    {
        var f = await OrgFixture.CreateAsync();
        var scoring = PartialFake<IScoringService>.Create(new());
        var handler = new FakeGeminiHandler();
        var controller = Controller(f, handler, f.ResponsibleId, data: new AiExamDataSource(scoring, f.Db));

        var result = await controller.GenerateImprovementSuggestions(f.ActiveExamId, CancellationToken.None);

        Assert.Equal(400, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task Classic_exam_generates_without_an_answer_key_and_sends_no_option_data()
    {
        var f = await OrgFixture.CreateAsync();
        var exam = await f.Db.Exams.SingleAsync(e => e.Id == f.ActiveExamId);
        exam.EvaluationType = EvaluationType.OpenEnded;
        await f.Db.SaveChangesAsync();

        var student = new StudentExamDetailDto(7, "203011099", "Ayşe Yılmazoğlu", "A", null, 1, 1, 0, 50, 0, 0, 0, 50, []);
        var analysis = new ExamAnalysisResponse(f.ActiveExamId, f.ActiveOfferingId, "BIL301", "Veri Yapıları", "2026-2027",
            ExamType.Final, 100, 2, false, 2, 2, 50, 50, 50, 0, 50, 50, [],
            [
                // The analysis puts a placeholder "A" key on classic questions; it must not reach the model.
                new QuestionAnalysisDto(1, 50, "A", 2, 0, 0, 100, [new("A", 0, 0, true), new("Boş", 0, 0, false)]),
                new QuestionAnalysisDto(2, 50, "A", 0, 2, 0, 0, [new("A", 0, 0, true), new("Boş", 0, 0, false)])
            ],
            [new LearningOutcomeAnalysisDto(11, "Yığınları açıklar", [1, 2], 50)],
            student, [student]);
        var scoring = PartialFake<IScoringService>.Create(new()
        {
            ["GetLearningOutcomesAsync"] = _ => Task.FromResult(ServiceResult<IReadOnlyList<LearningOutcomeDto>>.Ok(
                [new LearningOutcomeDto(11, "ÖÇ1", 1, "Yığınları açıklar", [1, 2])])),
            ["GetExamAnalysisAsync"] = _ => Task.FromResult(ServiceResult<ExamAnalysisResponse>.Ok(analysis))
        });
        var handler = new FakeGeminiHandler { Responder = _ => FakeGeminiHandler.Ok("{\"suggestions\":[]}") };
        var controller = Controller(f, handler, f.ResponsibleId, data: new AiExamDataSource(scoring, f.Db));

        var result = await controller.GenerateImprovementSuggestions(f.ActiveExamId, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        var body = handler.LastBody;
        Assert.Contains("açık uçlu (klasik)", body);
        Assert.DoesNotContain("dogruSik", body);
        Assert.DoesNotContain("yanlisSikOranlari", body);
        Assert.DoesNotContain("Ayşe", body);
    }

    [Fact]
    public async Task Instructor_accepts_edits_rejects_and_adds_own_evaluation_with_audit()
    {
        var f = await OrgFixture.CreateAsync();
        var a = new ImprovementSuggestion { ExamId = f.ActiveExamId, Text = "AI 1", OriginalText = "AI 1" };
        var b = new ImprovementSuggestion { ExamId = f.ActiveExamId, Text = "AI 2", OriginalText = "AI 2" };
        var c = new ImprovementSuggestion { ExamId = f.ActiveExamId, Text = "AI 3", OriginalText = "AI 3" };
        f.Db.ImprovementSuggestions.AddRange(a, b, c);
        await f.Db.SaveChangesAsync();
        var controller = Controller(f, new FakeGeminiHandler(), f.ResponsibleId, data: new FakeDataSource());

        var accepted = Ok(await controller.AcceptImprovementSuggestion(f.ActiveExamId, a.Id, new() { InstructorNote = "Katılıyorum" }, default));
        var edited = Ok(await controller.EditImprovementSuggestion(f.ActiveExamId, b.Id, new() { Text = "Düzeltilmiş öneri", InstructorNote = "n" }, default));
        var rejected = Ok(await controller.RejectImprovementSuggestion(f.ActiveExamId, c.Id, null, default));
        var own = Ok(await controller.AddInstructorEvaluation(f.ActiveExamId,
            new() { Text = "Laboratuvar saatini artıracağım.", RelatedQuestionNumber = 2, RelatedOutcomeId = 12 }, default));

        Assert.Equal((SuggestionStatus.Accepted, "Katılıyorum"), (accepted.Status, accepted.InstructorNote));
        Assert.Equal((SuggestionStatus.Edited, "Düzeltilmiş öneri", "AI 2"), (edited.Status, edited.Text, edited.OriginalText));
        Assert.Equal(SuggestionStatus.Rejected, rejected.Status);
        Assert.Equal((SuggestionSource.Instructor, SuggestionStatus.Accepted, "ÖÇ2"), (own.Source, own.Status, own.RelatedOutcomeCode));
        Assert.Equal(3, await f.Db.AuditLogs.CountAsync(l => l.Action == AuditActions.ImprovementSuggestionReviewed));

        var list = Assert.IsType<OkObjectResult>((await controller.ListImprovementSuggestions(f.ActiveExamId, default)).Result).Value
            as IReadOnlyList<ImprovementSuggestionDto>;
        Assert.Equal(4, list!.Count);

        var badOutcome = await controller.AddInstructorEvaluation(f.ActiveExamId, new() { Text = "Başka ders", RelatedOutcomeId = 999 }, default);
        Assert.Equal(400, Assert.IsType<ObjectResult>(badOutcome.Result).StatusCode);
    }

    [Fact]
    public async Task Suggestion_of_another_exam_cannot_be_reviewed_through_this_exam()
    {
        var f = await OrgFixture.CreateAsync();
        var foreign = new ImprovementSuggestion { ExamId = f.EemExamId, Text = "EEM önerisi" };
        f.Db.ImprovementSuggestions.Add(foreign);
        await f.Db.SaveChangesAsync();
        var controller = Controller(f, new FakeGeminiHandler(), f.ResponsibleId, data: new FakeDataSource());

        var result = await controller.AcceptImprovementSuggestion(f.ActiveExamId, foreign.Id, null, default);

        Assert.Equal(404, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        Assert.Equal(SuggestionStatus.Draft, (await f.Db.ImprovementSuggestions.SingleAsync()).Status);
    }

    // ==================== Authorization and invocation log ====================

    [Fact]
    public void Ai_exam_routes_are_scoped_and_the_invocation_log_is_faculty_management_only()
    {
        var scoped = FilterHarness.ScopedActions().Where(m => m.DeclaringType == typeof(AiController)).ToList();
        Assert.Equal(8, scoped.Count);

        var policy = typeof(AiInvocationsController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal(Policies.FacultyManagement, policy?.Policy);
    }

    [Fact]
    public async Task Ai_write_routes_need_edit_rights_on_the_exam()
    {
        var f = await OrgFixture.CreateAsync();
        var parse = FilterHarness.ScopedActions().Single(m => m.DeclaringType == typeof(AiController) && m.Name == nameof(AiController.ParseQuestionFile));
        var list = FilterHarness.ScopedActions().Single(m => m.DeclaringType == typeof(AiController) && m.Name == nameof(AiController.ListImprovementSuggestions));

        Assert.Null(await FilterHarness.RunAsync(Access(f, f.ResponsibleId), parse, f.ActiveExamId));
        Assert.Equal(404, FilterHarness.StatusOf(await FilterHarness.RunAsync(Access(f, f.OutsiderId), parse, f.ActiveExamId)));
        Assert.Equal(404, FilterHarness.StatusOf(await FilterHarness.RunAsync(Access(f, f.ResponsibleId), parse, f.EemExamId)));
        // Department head sees the suggestions only after the report is sent (madde 11) and never runs the AI on the exam.
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(Access(f, f.HeadBmId), list, f.ActiveExamId)));
        Assert.Equal(403, FilterHarness.StatusOf(await FilterHarness.RunAsync(Access(f, f.HeadBmId), parse, f.ActiveExamId)));
    }

    [Fact]
    public async Task Invocation_log_lists_model_version_user_and_outcome()
    {
        var f = await OrgFixture.CreateAsync();
        f.Db.AiInvocations.AddRange(
            new AiInvocation { OccurredAt = DateTime.UtcNow.AddMinutes(-5), UserId = f.ResponsibleId, Feature = AiFeatures.OutcomeMapping, Model = "gemini-3.8-flash", ModelVersion = "v1", PromptSummary = "p", InputSummary = "i", Succeeded = true },
            new AiInvocation { OccurredAt = DateTime.UtcNow, UserId = f.ResponsibleId, Feature = AiFeatures.AnswerKeyParsing, Model = "gemini-3.8-flash", PromptSummary = "p", InputSummary = "i", Succeeded = false, ErrorMessage = "hata" });
        await f.Db.SaveChangesAsync();

        var result = await new AiInvocationsController(f.Db).List(null, null, 1, 50, default);

        var page = Assert.IsType<OkObjectResult>(result.Result).Value as PagedResult<AiInvocationDto>;
        Assert.Equal(2, page!.TotalCount);
        Assert.Equal(AiFeatures.AnswerKeyParsing, page.Items[0].Feature);
        Assert.Equal("resp", page.Items[0].UserName);
        Assert.False(page.Items[0].Succeeded);
        Assert.Equal("v1", page.Items[1].ModelVersion);
    }

    // ==================== helpers ====================

    private static T Ok<T>(ActionResult<T> result) => (T)Assert.IsType<OkObjectResult>(result.Result).Value!;

    private static System.Text.Json.Nodes.JsonObject AiJsonSchema() =>
        new() { ["type"] = "OBJECT", ["properties"] = new System.Text.Json.Nodes.JsonObject() };

    private static IAiGateway Gateway(OrgFixture f, FakeGeminiHandler handler, int userId, string? apiKey = "test-key") =>
        new AiGateway(FakeGeminiHandler.Client(handler, apiKey), f.Db, new FakeCurrentUser(userId));

    private static AiController Controller(OrgFixture f, FakeGeminiHandler handler, int userId, string? apiKey = "test-key", IAiExamDataSource? data = null)
    {
        var gateway = Gateway(f, handler, userId, apiKey);
        data ??= new FakeDataSource();
        var user = new FakeCurrentUser(userId);
        return new AiController(
            new AiAnswerKeyService(f.Db, gateway),
            new AiOutcomeMappingService(f.Db, data, gateway),
            new AiImprovementService(f.Db, data, gateway, user, new AuditLogger(f.Db, user)))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private static SelcukSDS.Api.Services.Access.IAccessScopeService Access(OrgFixture f, int userId) =>
        new SelcukSDS.Api.Services.Access.AccessScopeService(f.Db, new FakeCurrentUser(userId));

    private static IFormFile FormFile(Stream content, string name) =>
        new FormFile(content, 0, content.Length, "file", name);

    private static AiExamAggregates Aggregates() => new(
        QuestionCount: 3, Participants: 20, MaxScore: 100, AverageScore: 55, MedianScore: 50, StandardDeviation: 12,
        ClassSuccessRate: 60,
        Questions:
        [
            new AiQuestionAggregate(1, "A", 80m, 0m, "B", 15m, new Dictionary<string, decimal> { ["B"] = 15m, ["C"] = 5m }),
            new AiQuestionAggregate(2, "B", 30m, 5m, "C", 45m, new Dictionary<string, decimal> { ["A"] = 20m, ["C"] = 45m }),
            new AiQuestionAggregate(3, "C", 55m, 0m, "A", 25m, new Dictionary<string, decimal> { ["A"] = 25m, ["B"] = 20m })
        ],
        Outcomes:
        [
            new AiOutcomeAggregate(11, "ÖÇ1", "Yığınları açıklar", [1], 80m),
            new AiOutcomeAggregate(12, "ÖÇ2", "Ağaçları açıklar", [2, 3], 40.5m)
        ]);

    private sealed class FakeDataSource : IAiExamDataSource
    {
        public Task<ServiceResult<IReadOnlyList<AiOutcome>>> GetOutcomesAsync(int examId, CancellationToken ct) =>
            Task.FromResult(ServiceResult<IReadOnlyList<AiOutcome>>.Ok(
            [
                new AiOutcome(11, "ÖÇ1", "Yığınları açıklar", [1]),
                new AiOutcome(12, "ÖÇ2", "Ağaçları açıklar", [2, 3]),
                new AiOutcome(13, "ÖÇ3", "Karmaşıklığı analiz eder", [])
            ]));

        public Task<ServiceResult<AiExamAggregates>> GetAggregatesAsync(int examId, CancellationToken ct) =>
            Task.FromResult(ServiceResult<AiExamAggregates>.Ok(Aggregates()));
    }

    private static MemoryStream Docx(string bodyXml)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("word/document.xml");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write($"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"
                            xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math">
                <w:body>{bodyXml}</w:body></w:document>
                """);
        }
        ms.Position = 0;
        return ms;
    }
}
