namespace ManageLogin.tools.tikTok.model
{
    /// <summary>Một hashtag trong bảng "thịnh hành" của TikTok Creative Center (khu vực Hoa Kỳ).</summary>
    public sealed class TikTokKeywordRow
    {
        public int Rank { get; init; }

        /// <summary>Hashtag đúng như trên TikTok, có dấu # (ví dụ "#halloweekend").</summary>
        public string Hashtag { get; init; } = string.Empty;

        /// <summary>Số bài đăng như TikTok hiển thị (ví dụ "142.4K").</summary>
        public string PostsText { get; init; } = string.Empty;

        /// <summary>Số lượt xem như TikTok hiển thị (ví dụ "165.4M").</summary>
        public string ViewsText { get; init; } = string.Empty;

        /// <summary>Số bài đăng đã quy đổi về số thực (142.4K -> 142400).</summary>
        public long Posts { get; init; }

        /// <summary>Số lượt xem đã quy đổi về số thực.</summary>
        public long Views { get; init; }

        /// <summary>Nhóm ngành TikTok gắn cho hashtag (ví dụ "Food &amp; Beverage").</summary>
        public IReadOnlyList<string> Industries { get; init; } = Array.Empty<string>();

        /// <summary>Từ khóa không có dấu #.</summary>
        public string Keyword => Hashtag.TrimStart('#');

        public string IndustriesText => string.Join(" · ", Industries);

        /// <summary>Lượt xem trung bình trên mỗi bài. Số cao trên ít bài nghĩa là chủ đề đang bùng nổ.</summary>
        public double ViewsPerPost => Posts > 0 ? (double)Views / Posts : 0;

        /// <summary>Tỷ trọng lượt xem trong danh sách vừa đọc (gán bởi TikTokKeywordAnalyzer.ApplyViewShares).</summary>
        public double ViewShare { get; set; }
    }
}
