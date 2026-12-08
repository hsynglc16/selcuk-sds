namespace SelcukSDS.Api.Services.Bologna;

public sealed class BolognaUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface IBolognaClient
{
    Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct);
    Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct);
}

/// <summary>HTTP access to bologna.selcuk.edu.tr. No caching: every import reads the live site.</summary>
public sealed class BolognaClient(HttpClient http) : IBolognaClient
{
    public const string BaseUrl = "https://bologna.selcuk.edu.tr";

    public Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct) =>
        GetAsync($"{BaseUrl}/tr/Dersler/{Uri.EscapeDataString(programId)}", ct);

    public Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct) =>
        GetAsync($"{BaseUrl}/Home/IDersAyrinti?id={Uri.EscapeDataString(bolognaCourseId)}&lang=tr&programId={Uri.EscapeDataString(programId)}", ct);

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var response = await http.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new BolognaUnavailableException($"Bologna HTTP {(int)response.StatusCode}");
            }

            return await response.Content.ReadAsStringAsync(cts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new BolognaUnavailableException("Bologna sitesine ulaşılamadı.", ex);
        }
    }
}
