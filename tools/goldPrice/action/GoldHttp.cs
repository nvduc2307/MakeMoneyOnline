using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ManageLogin.tools.goldPrice.action
{
    /// <summary>
    /// HttpClient dùng chung cho các nguồn giá vàng. User-Agent ghi đúng tên app (không giả trình duyệt):
    /// Yahoo từ chối yêu cầu không có User-Agent, còn các nguồn khác không quan tâm.
    /// </summary>
    internal static class GoldHttp
    {
        public static readonly HttpClient Client = Create();

        private static HttpClient Create()
        {
            var client = new HttpClient(new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            })
            {
                Timeout = TimeSpan.FromSeconds(15),
            };
            var version = typeof(GoldHttp).Assembly.GetName().Version;
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"ManageLogin/{version?.ToString(3) ?? "1.0"}");
            return client;
        }

        /// <param name="bearerToken">Nếu có, gửi kèm header "Authorization: Bearer ...".</param>
        public static async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct, string? bearerToken = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (bearerToken != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            using var response = await Client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})", null, response.StatusCode);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }

        /// <summary>Đọc số từ phần tử JSON là số hoặc chuỗi số ("13380000"). Rỗng hoặc không đọc được thì trả null.</summary>
        public static double? ReadNumber(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.String when double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) => v,
            _ => null,
        };

        public static double? ReadNumber(JsonElement parent, string property) =>
            parent.TryGetProperty(property, out var e) ? ReadNumber(e) : null;

        public static string? ReadString(JsonElement parent, string property) =>
            parent.TryGetProperty(property, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
    }
}
