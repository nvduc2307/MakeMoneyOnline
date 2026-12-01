namespace ManageLogin.tools.pod.model
{
    /// <summary>Mức rủi ro của một từ khóa, theo quy tắc Merch by Amazon do AI đánh giá.</summary>
    public enum PodKeywordRisk
    {
        Safe,
        Uncertain,
        Risky,
    }

    /// <summary>
    /// Mức tìm kiếm do AI ước lượng từ kiến thức chung, KHÔNG phải số liệu lượt tìm kiếm thật.
    /// </summary>
    public enum PodKeywordDemand
    {
        Unknown = 0,
        Low = 1,
        Medium = 2,
        High = 3,
    }

    /// <summary>Một từ khóa tiếng Anh gợi ý cho listing áo thun POD.</summary>
    public sealed class PodKeywordItem
    {
        public string Keyword { get; init; } = string.Empty;

        /// <summary>Loại từ khóa: Biến thể, Dịp lễ, Đối tượng, Sở thích hoặc Phong cách.</summary>
        public string Kind { get; init; } = string.Empty;

        public PodKeywordRisk Risk { get; init; }

        /// <summary>Mức tìm kiếm AI ước lượng. Chỉ là ước lượng, không phải dữ liệu thị trường.</summary>
        public PodKeywordDemand Demand { get; init; }

        public string DemandText => Demand switch
        {
            PodKeywordDemand.High => "Cao",
            PodKeywordDemand.Medium => "Trung bình",
            PodKeywordDemand.Low => "Thấp",
            _ => "Chưa rõ",
        };

        /// <summary>Số thứ tự để sắp xếp cột mức tìm kiếm theo đúng thứ tự Cao > Trung bình > Thấp.</summary>
        public int DemandRank => (int)Demand;

        /// <summary>Ghi chú ngắn bằng tiếng Việt do AI viết.</summary>
        public string Note { get; init; } = string.Empty;

        public string RiskText => Risk switch
        {
            PodKeywordRisk.Safe => "An toàn",
            PodKeywordRisk.Uncertain => "Chưa chắc",
            _ => "Rủi ro",
        };
    }
}
