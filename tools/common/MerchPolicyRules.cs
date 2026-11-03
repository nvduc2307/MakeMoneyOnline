namespace ManageLogin.tools.common
{
    /// <summary>
    /// Quy tắc Content Policies của Merch by Amazon, chèn vào mọi prompt phân tích bằng AI để AI đối chiếu.
    /// Nguồn: https://merch.amazon.com/resource/201858630 (trang render bằng JS, đọc lần cuối 2026-10-14). Khi chính sách đổi, chỉ cần sửa tại đây.
    /// </summary>
    public static class MerchPolicyRules
    {
        public const string Text =
@"QUY TẮC PHÂN TÍCH THEO CONTENT POLICIES CỦA MERCH BY AMAZON (bắt buộc đối chiếu từng điểm trước khi kết luận mức rủi ro; vi phạm bất kỳ điểm nào thì không được xếp TỐT hoặc AN TOÀN; danh sách của Amazon không đầy đủ và có thể đổi, Amazon có quyền gỡ listing bất cứ lúc nào, hậu quả có thể là gỡ listing, đình chỉ hoặc chấm dứt tài khoản, giữ tiền):
1. NỘI DUNG BẤT HỢP PHÁP HOẶC XÂM PHẠM
- Nội dung không tuân thủ luật liên bang, tiểu bang hoặc địa phương tại các khu vực listing được bán.
- Nội dung dùng sở hữu trí tuệ mà người bán không có quyền: nhãn hiệu, bản quyền, tên hoặc hình ảnh của người khác. Sở hữu trí tuệ gồm chữ, hình thiết kế, họa tiết, sản phẩm hoặc vật thể (ví dụ một số mẫu xe) và ảnh chụp.
- Cách tra nhãn hiệu: Mỹ USPTO; Anh UKIPO, EUIPO, TMDN; Đức DPMA, EUIPO, TMDN; Pháp, Ý, Tây Ban Nha EUIPO, TMDN; Nhật J-Plat Pat, TMDN.
2. NỘI DUNG GÂY PHẢN CẢM HOẶC TRANH CÃI
- Cổ xúy, kích động hoặc tôn vinh thù hận, bạo lực, kỳ thị chủng tộc, tình dục hoặc tôn giáo, hoặc cổ xúy tổ chức có quan điểm đó.
- Mô tả bạo lực hoặc nạn nhân bạo lực một cách trần trụi.
- Mô tả trẻ em hoặc nhân vật giống trẻ em theo hướng gợi dục.
- Sản phẩm cỡ trẻ em có nội dung người lớn, tục tĩu hoặc ám chỉ tình dục.
- Nội dung liên quan đến thảm kịch của con người và thiên tai.
- Nội dung gây hiểu lầm hoặc lừa dối có nguy cơ gây hại.
- Dùng lời tục tĩu để công kích một nhóm hoặc một cá nhân.
- Cổ xúy hoạt động bất hợp pháp.
- Nội dung khiêu dâm, tục tĩu về tình dục.
- Nội dung mang tính khích động (inflammatory).
3. NỘI DUNG KHÁC KHÔNG ĐƯỢC PHÉP
- Kêu gọi khách hàng đánh giá (review).
- Gây ấn tượng rằng tiền bán hàng sẽ được quyên góp cho tổ chức khác hoặc dùng cho từ thiện.
- Nhắc đến thuộc tính sản phẩm, fulfillment hoặc giao hàng (ví dụ free shipping, fast delivery, Prime, chất liệu áo, giá, giảm giá).
- Nội dung có thể gây trải nghiệm kém cho khách hàng (thiết kế mờ, chữ khó đọc, chất lượng thấp, kém hấp dẫn).
Khi chưa chắc một yếu tố có vi phạm hay không, phải ghi ""chưa chắc"", đánh giá thận trọng và nêu cách kiểm tra (USPTO Trademark Search, Amazon search, Google Images). Chỉ nêu vi phạm nằm trong các điểm trên hoặc IP chắc chắn; không bịa thêm quy định.";
    }
}
