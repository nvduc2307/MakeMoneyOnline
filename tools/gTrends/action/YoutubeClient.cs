using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using ManageLogin.tools.gTrends.model;

namespace ManageLogin.tools.gTrends.action
{
    /// <summary>
    /// Tìm video và đọc thông tin video trên YouTube bằng cách đọc dữ liệu JSON nhúng trong trang
    /// (ytInitialData / ytInitialPlayerResponse); YouTube Data API cần key nên không dùng.
    /// </summary>
    public sealed class YoutubeClient
    {
        private const int MaxResults = 30;

        private static readonly HttpClient Http = CreateClient();

        private static readonly Regex InitialData =
            new(@"var ytInitialData = (\{.*?\});</script>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex ChannelIdRegex = new("\"browseId\":\"(UC[\\w-]{22})\"", RegexOptions.Compiled);
        private static readonly Regex JoinedRegex = new("\"joinedDateText\":\\{\"content\":\"[^\"\\d]*([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex JoinedDate = new(@"(\d+)\s*thg\s*(\d+),\s*(\d{4})", RegexOptions.Compiled);
        private static readonly Regex SubscribersRegex = new("\"subscriberCountText\":\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex VideoCountRegex = new("\"videoCountText\":\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex TotalViewsRegex = new("\"viewCountText\":\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex CountryRegex = new("\"country\":\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, YoutubeChannelInfo> ChannelCache = new();
        private static readonly Regex PlayerResponse =
            new(@"var ytInitialPlayerResponse = (\{.*?\});(?:var |</script>)", RegexOptions.Compiled | RegexOptions.Singleline);

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("vi-VN,vi;q=0.9");
            // Bỏ qua trang đồng ý cookie của YouTube (hiện ở một số quốc gia).
            client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", "CONSENT=YES+1; SOCS=CAI");
            return client;
        }

        public async Task<List<YoutubeVideo>> SearchAsync(string keyword, string geo, CancellationToken ct)
        {
            var url = $"https://www.youtube.com/results?search_query={Uri.EscapeDataString(keyword)}&hl=vi&gl={geo}";
            var html = await Http.GetStringAsync(url, ct);
            using var doc = ParseEmbeddedJson(InitialData, html);

            var videos = new List<YoutubeVideo>();
            foreach (var renderer in FindAll(doc.RootElement, "videoRenderer"))
            {
                var id = Str(renderer, "videoId");
                if (id.Length == 0) continue;
                videos.Add(new YoutubeVideo
                {
                    Id = id,
                    Title = Text(renderer, "title"),
                    Channel = Text(renderer, "ownerText"),
                    ChannelId = ChannelIdRegex.Match(renderer.GetRawText()).Groups[1].Value,
                    IsVerified = renderer.TryGetProperty("ownerBadges", out var badges) && badges.GetRawText().Contains("VERIFIED"),
                    Views = Text(renderer, "viewCountText"),
                    Published = Text(renderer, "publishedTimeText"),
                    Duration = Text(renderer, "lengthText"),
                    ThumbnailUrl = $"https://i.ytimg.com/vi/{id}/mqdefault.jpg",
                    Snippet = renderer.TryGetProperty("detailedMetadataSnippets", out var snippets) && snippets.GetArrayLength() > 0
                        ? Text(snippets[0], "snippetText") : "",
                });
                if (videos.Count >= MaxResults) break;
            }
            return videos;
        }

        /// <summary>Đọc trang giới thiệu của kênh: ngày tham gia, số người đăng ký, số video, tổng lượt xem, quốc gia (có nhớ lại kết quả).</summary>
        public async Task<YoutubeChannelInfo> GetChannelInfoAsync(string channelId, CancellationToken ct)
        {
            if (ChannelCache.TryGetValue(channelId, out var cached)) return cached;

            var html = await Http.GetStringAsync($"https://www.youtube.com/channel/{channelId}/about?hl=vi", ct);
            var data = InitialData.Match(html);
            if (!data.Success) throw new InvalidOperationException("Không đọc được trang kênh.");
            var json = data.Groups[1].Value;

            var info = new YoutubeChannelInfo
            {
                SubscribersText = Group(SubscribersRegex, json),
                Country = Group(CountryRegex, json),
            };
            info.Subscribers = ParseCount(info.SubscribersText);
            info.VideoCount = (int)ParseCount(Group(VideoCountRegex, json));
            info.TotalViews = ParseCount(Group(TotalViewsRegex, json));

            var joined = Group(JoinedRegex, json);
            var dm = JoinedDate.Match(joined);
            if (dm.Success)
            {
                info.JoinedText = dm.Value;
                try { info.Joined = new DateTime(int.Parse(dm.Groups[3].Value), int.Parse(dm.Groups[2].Value), int.Parse(dm.Groups[1].Value)); }
                catch (ArgumentOutOfRangeException) { }
            }
            else info.JoinedText = joined;

            ChannelCache[channelId] = info;
            return info;
        }

        private static string Group(Regex regex, string text) => regex.Match(text).Groups[1].Value;

        /// <summary>Đổi chữ số kiểu tiếng Việt thành số: "102 N người đăng ký" = 102.000, "5,08 Tr" = 5.080.000, "1.797 video" = 1797.</summary>
        private static double ParseCount(string text)
        {
            var m = Regex.Match(text, @"^([\d.,]+)\s*(N|Tr|T)?\b");
            if (!m.Success) return 0;
            var digits = m.Groups[1].Value.Replace(".", "").Replace(",", ".");
            if (!double.TryParse(digits, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)) return 0;
            return m.Groups[2].Value switch { "N" => n * 1_000, "Tr" => n * 1_000_000, "T" => n * 1_000_000_000, _ => n };
        }

        public async Task<YoutubeVideoDetails> GetDetailsAsync(string videoId, CancellationToken ct)
        {
            var html = await Http.GetStringAsync($"https://www.youtube.com/watch?v={videoId}&hl=vi", ct);
            using var doc = ParseEmbeddedJson(PlayerResponse, html);
            if (!doc.RootElement.TryGetProperty("videoDetails", out var d))
                throw new InvalidOperationException("Không đọc được thông tin video (video bị giới hạn hoặc đã bị gỡ).");

            var seconds = int.TryParse(Str(d, "lengthSeconds"), out var s) ? s : 0;
            return new YoutubeVideoDetails
            {
                Title = Str(d, "title"),
                Author = Str(d, "author"),
                Description = Str(d, "shortDescription"),
                Duration = TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss"),
                Keywords = d.TryGetProperty("keywords", out var kw) && kw.ValueKind == JsonValueKind.Array
                    ? kw.EnumerateArray().Select(k => k.GetString() ?? "").Where(k => k.Length > 0).ToList() : new(),
            };
        }

        private static JsonDocument ParseEmbeddedJson(Regex pattern, string html)
        {
            var match = pattern.Match(html);
            if (!match.Success)
                throw new InvalidOperationException("YouTube không trả về dữ liệu như mong đợi (có thể bị chặn tạm thời hoặc đổi cấu trúc trang).");
            return JsonDocument.Parse(match.Groups[1].Value);
        }

        private static IEnumerable<JsonElement> FindAll(JsonElement node, string name)
        {
            switch (node.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var prop in node.EnumerateObject())
                    {
                        if (prop.Name == name && prop.Value.ValueKind == JsonValueKind.Object) yield return prop.Value;
                        else foreach (var inner in FindAll(prop.Value, name)) yield return inner;
                    }
                    break;
                case JsonValueKind.Array:
                    foreach (var item in node.EnumerateArray())
                        foreach (var inner in FindAll(item, name)) yield return inner;
                    break;
            }
        }

        private static string Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        /// <summary>Đọc trường văn bản của YouTube: dạng {simpleText} hoặc {runs:[{text}]}.</summary>
        private static string Text(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Object) return "";
            if (v.TryGetProperty("simpleText", out var simple)) return simple.GetString() ?? "";
            return v.TryGetProperty("runs", out var runs) && runs.ValueKind == JsonValueKind.Array
                ? string.Concat(runs.EnumerateArray().Select(r => Str(r, "text")))
                : "";
        }
    }
}
