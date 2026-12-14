using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// ---------- Yapılandırma ----------
var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
jwtOptions.EnsureValid();
builder.Services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));

// Barındırma servisleri (Render vb.) veritabanını DATABASE_URL ile verir; varsa o kullanılır.
var databaseUrl = configuration["DATABASE_URL"];
var connectionString = !string.IsNullOrWhiteSpace(databaseUrl)
    ? DatabaseUrl.ToConnectionString(databaseUrl)
    : configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection yapılandırması eksik.");

// ---------- Servisler ----------
var useInMemoryDb = configuration.GetValue("Database:UseInMemory", false)
    || (builder.Environment.IsDevelopment() && !DatabaseInitializer.CanConnectToPostgres(connectionString));

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (useInMemoryDb)
    {
        options.UseInMemoryDatabase("SelcukSDS_LocalDevDb");
    }
    else
    {
        options.UseNpgsql(connectionString);
    }
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<IPasswordHasher>(_ => new BCryptPasswordHasher());
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
builder.Services.AddSingleton<IFileParsingService, FileParsingService>();
builder.Services.AddSingleton<BolognaSourceSettings>();
builder.Services.AddHttpClient<IBolognaClient, BolognaClient>(client =>
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SelcukSDS-BolognaClient/2.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        AllowAutoRedirect = true
    });
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IStaffDirectory, StaffDirectoryClient>(client =>
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SelcukSDS-StaffDirectory/1.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        AllowAutoRedirect = true
    });
builder.Services.AddScoped<IBolognaImportService, BolognaImportService>();
builder.Services.AddScoped<IBolognaTermSetupService, BolognaTermSetupService>();
builder.Services.AddScoped<IOutcomeSetService, OutcomeSetService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Assessment.IAssessmentPlanService, SelcukSDS.Api.Services.Assessment.AssessmentPlanService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Assessment.ITermEvaluationService, SelcukSDS.Api.Services.Assessment.TermEvaluationService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Reports.IReportService, SelcukSDS.Api.Services.Reports.ReportService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Reports.ICourseReportService, SelcukSDS.Api.Services.Reports.CourseReportService>();
builder.Services.AddScoped<IMatchingService, MatchingService>();
builder.Services.AddScoped<IScoringService, ScoringService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Booklets.IBookletMappingService, SelcukSDS.Api.Services.Booklets.BookletMappingService>();
builder.Services.AddSingleton<ITemporaryPasswordService, TemporaryPasswordService>();
builder.Services.Configure<SelcukSDS.Api.Services.Email.SmtpOptions>(configuration.GetSection(SelcukSDS.Api.Services.Email.SmtpOptions.SectionName));
builder.Services.Configure<SelcukSDS.Api.Services.Email.GmailApiOptions>(configuration.GetSection(SelcukSDS.Api.Services.Email.GmailApiOptions.SectionName));
builder.Services.AddSingleton<SelcukSDS.Api.Services.Email.SmtpEmailSender>();
builder.Services.AddHttpClient<SelcukSDS.Api.Services.Email.GmailApiEmailSender>(client => client.Timeout = TimeSpan.FromSeconds(30));
// Gmail API (HTTPS) when Gmail__ClientId/ClientSecret/RefreshToken are set, e.g. on hosts that block SMTP ports; otherwise SMTP.
builder.Services.AddTransient<SelcukSDS.Api.Services.Email.IEmailSender>(sp =>
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SelcukSDS.Api.Services.Email.GmailApiOptions>>().Value.IsConfigured
        ? sp.GetRequiredService<SelcukSDS.Api.Services.Email.GmailApiEmailSender>()
        : sp.GetRequiredService<SelcukSDS.Api.Services.Email.SmtpEmailSender>());
builder.Services.AddScoped<IAccessScopeService, AccessScopeService>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
// AI (Gemini REST). The key is read from user-secrets/env (Gemini:ApiKey); without it AI endpoints return 503.
builder.Services.Configure<SelcukSDS.Api.Services.Ai.GeminiOptions>(configuration.GetSection(SelcukSDS.Api.Services.Ai.GeminiOptions.SectionName));
builder.Services.AddHttpClient<SelcukSDS.Api.Services.Ai.IGeminiClient, SelcukSDS.Api.Services.Ai.GeminiClient>(client =>
    client.Timeout = TimeSpan.FromSeconds(Math.Max(5, configuration.GetValue("Gemini:TimeoutSeconds", 170)) + 5));
builder.Services.AddSingleton<SelcukSDS.Api.Services.SystemAdmin.SettingsProtector>();
builder.Services.AddSingleton<SelcukSDS.Api.Services.SystemAdmin.AiRuntimeSettings>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Ai.IAiGateway, SelcukSDS.Api.Services.Ai.AiGateway>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Ai.IAiExamDataSource, SelcukSDS.Api.Services.Ai.AiExamDataSource>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Ai.IAiAnswerKeyService, SelcukSDS.Api.Services.Ai.AiAnswerKeyService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Ai.IAiOutcomeMappingService, SelcukSDS.Api.Services.Ai.AiOutcomeMappingService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Ai.IAiImprovementService, SelcukSDS.Api.Services.Ai.AiImprovementService>();
builder.Services.AddScoped<SelcukSDS.Api.Services.Improvement.IContinuousImprovementService, SelcukSDS.Api.Services.Improvement.ContinuousImprovementService>();

builder.Services
    .AddControllers(options =>
    {
        options.Filters.Add<PasswordChangeRequiredFilter>();
        options.Filters.Add<ScopeAuthorizationFilter>();
        options.Filters.Add<SelcukSDS.Api.Services.Audit.AuditOperationFilter>();
    })
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<SelcukSDS.Api.Common.ErrorLogExceptionHandler>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwtOptions.CreateSigningKey(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = AppClaimTypes.Name
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.FacultyManagement, policy => policy.RequireClaim(AppClaimTypes.FacultyManagement, "true"));
    options.AddPolicy(Policies.SystemAdmin, policy => policy.RequireClaim(AppClaimTypes.SystemAdmin, "true"));
    options.AddPolicy(Policies.FacultyManagementOrSystemAdmin, policy => policy.RequireAssertion(ctx =>
        ctx.User.HasClaim(AppClaimTypes.FacultyManagement, "true") || ctx.User.HasClaim(AppClaimTypes.SystemAdmin, "true")));

    // Açıkça [AllowAnonymous] işaretlenmeyen her endpoint kimlik doğrulama gerektirir.
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Selçuk Üniversitesi SDS API",
        Version = "v1",
        Description = "Sınav Değerlendirme Sistemi — Teknoloji Fakültesi"
    });

    var scheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "POST /api/auth/login ile alınan token'ı girin.",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    options.AddSecurityDefinition("Bearer", scheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement { [scheme] = Array.Empty<string>() });
});

// ---------- Pipeline ----------
var app = builder.Build();

if (useInMemoryDb)
{
    app.Logger.LogWarning(
        "UYARI: PostgreSQL'e bağlanılamadı veya Database:UseInMemory açık; uygulama BELLEK-İÇİ veritabanıyla çalışıyor. " +
        "Veriler uygulama kapanınca KAYBOLUR. Kalıcı kullanım için PostgreSQL'i başlatıp bağlantı cümlesini kontrol edin.");
}

if (configuration.GetValue("Database:AutoMigrate", true))
{
    var seedOptions = configuration.GetSection(SeedOptions.SectionName).Get<SeedOptions>() ?? new SeedOptions();
    await DatabaseInitializer.InitializeAsync(app.Services, seed: configuration.GetValue("Database:Seed", true), seedOptions);
}

app.UseForwardedHeaders(new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
        | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto,
    KnownNetworks = { }, KnownProxies = { }
});
app.UseExceptionHandler();
app.UseStatusCodePages();

// Tek servis yayını: frontend derlemesi wwwroot'a konduysa (kök Dockerfile) aynı adresten sunulur.
var serveSpa = Directory.Exists(Path.Combine(app.Environment.ContentRootPath, "wwwroot"));
if (serveSpa)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

if (app.Environment.IsDevelopment() || configuration.GetValue("Swagger:Enabled", false))
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.DocumentTitle = "Selçuk SDS API");
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }))
    .AllowAnonymous()
    .WithTags("Health");

if (serveSpa)
{
    // React Router yolları için index.html; bilinmeyen /api adresleri JSON 404 olarak kalır.
    app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous().ExcludeFromDescription();
    app.MapFallbackToFile("index.html").AllowAnonymous();
}

app.Run();

public partial class Program;
