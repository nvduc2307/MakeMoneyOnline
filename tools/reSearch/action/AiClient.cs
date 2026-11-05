using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace ManageLogin.tools.reSearch.action
{
    public static class AiProviders
    {
        public const string Gemini = "gemini";
        public const string Claude = "claude";
        /// <summary>Claude Code CLI đã đăng nhập sẵn trên máy (dùng gói Pro/Max, không cần API key).</summary>
        public const string ClaudeCli = "claude-cli";

        /// <summary>Codex (ứng dụng ChatGPT/Codex) đã đăng nhập sẵn trên máy, dùng gói ChatGPT, không cần API key.</summary>
        public const string CodexCli = "codex-cli";

        public static readonly string[] All = { Gemini, Claude, ClaudeCli, CodexCli };

        /// <summary>Không truyền -m: để Codex dùng model mặc định của tài khoản ChatGPT.</summary>
        public const string CodexDefaultModel = "mặc định";

        public static bool RequiresKey(string provider) => provider is not (ClaudeCli or CodexCli);

        public static string DisplayName(string provider) => provider switch
        {
            Claude => "Claude API",
            ClaudeCli => "Claude Code",
            CodexCli => "ChatGPT (Codex)",
            _ => "Gemini"
        };

        public static string DefaultModel(string provider) => provider switch
        {
            Claude => "claude-haiku-4-5-20251001",
            ClaudeCli => "haiku",
            CodexCli => CodexDefaultModel,
            _ => "gemini-3.8-flash"
        };

        public static string[] SuggestedModels(string provider) => provider switch
        {
            Claude => new[] { "claude-haiku-4-5-20251001", "claude-sonnet-5-5", "claude-opus-5-5", "claude-fable-5-1" },
            ClaudeCli => new[] { "haiku", "sonnet", "opus", "fable" },
            CodexCli => new[] { CodexDefaultModel, "gpt-5.5", "gpt-5.6-luna", "gpt-5.6-terra", "gpt-6-luna" },
            _ => new[] { "gemini-3.8-flash", "gemini-3.5-flash-lite", "gemini-3.1-pro-preview" }
        };

        public static string KeyHelpUrl(string provider) => provider == Claude
            ? "https://console.anthropic.com/settings/keys"
            : "https://aistudio.google.com/apikey";
    }

    /// <summary>Gọi API của Gemini (Google AI Studio) hoặc Claude (Anthropic) để sinh văn bản từ một prompt.</summary>
    public static class AiClient
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

        /// <summary>Ảnh gửi kèm prompt để AI xem: loại ảnh (image/jpeg...) và dữ liệu base64.</summary>
        public record AiImage(string MediaType, string Base64);

        private static readonly HttpClient ImageHttp = CreateImageClient();

        private static HttpClient CreateImageClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0 Safari/537.36");
            return client;
        }

        /// <summary>
        /// Tải ảnh sản phẩm để gửi cho AI. Thử bản độ phân giải cao hơn trước (thumbnail 320px khó đọc chữ trên áo), lỗi thì dùng URL gốc.
        /// Trả về null nếu không tải được (khi đó phân tích chỉ dựa vào title).
        /// </summary>
        public static async Task<AiImage?> DownloadImageAsync(string? imageUrl, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(imageUrl)) return null;

            var candidates = new List<string>();
            var upgraded = System.Text.RegularExpressions.Regex.Replace(imageUrl, @"\._[A-Z]{2}_?[A-Z]{0,2}\d+_\.", "._AC_UL640_.");
            upgraded = System.Text.RegularExpressions.Regex.Replace(upgraded, @"/il_\d+x[\dN]+\.", "/il_794xN.");
            if (upgraded != imageUrl) candidates.Add(upgraded);
            candidates.Add(imageUrl);

            foreach (var url in candidates)
            {
                try
                {
                    var bytes = await ImageHttp.GetByteArrayAsync(url, ct);
                    if (bytes.Length is < 500 or > 4_500_000) continue;
                    var type = SniffImageType(bytes);
                    if (type != null) return new AiImage(type, Convert.ToBase64String(bytes));
                }
                catch (OperationCanceledException) { throw; }
                catch { /* thử URL tiếp theo */ }
            }
            return null;
        }

        private static string? SniffImageType(byte[] b)
        {
            if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8) return "image/jpeg";
            if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
            if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E') return "image/webp";
            if (b.Length > 4 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F') return "image/gif";
            return null;
        }

        public static Task<string> GenerateAsync(string provider, string? apiKey, string model, string prompt, AiImage? image = null, CancellationToken ct = default) =>
            provider switch
            {
                AiProviders.ClaudeCli => GenerateClaudeCliAsync(model, prompt, image, ct),
                AiProviders.CodexCli => GenerateCodexCliAsync(model, prompt, image, ct),
                AiProviders.Claude => GenerateClaudeAsync(apiKey!, model, prompt, image, ct),
                _ => GenerateGeminiAsync(apiKey!, model, prompt, image, ct)
            };

        /// <summary>
        /// Chạy `claude -p` (Claude Code) với phiên đăng nhập sẵn có trên máy. Prompt gửi qua stdin.
        /// Tắt công cụ và không lưu phiên; chạy ở thư mục tạm để không nạp CLAUDE.md của dự án nào.
        /// </summary>
        private static async Task<string> GenerateClaudeCliAsync(string model, string prompt, AiImage? image, CancellationToken ct)
        {
            var psi = new System.Diagnostics.ProcessStartInfo("claude")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetTempPath()
            };
            // Thay system prompt mặc định bằng bản tối giản: bản mặc định nạp memory/hướng dẫn dùng công cụ, khiến model
            // cố gọi công cụ (đã bị tắt) và in ra "Tool: bash ..." thay vì trả lời.
            const string systemPrompt = "You are a text-only assistant. You have no tools, no files and no memory. Answer the user's request directly in plain text.";
            // Có ảnh: chế độ stream-json mới nhận được khối ảnh (một dòng JSON qua stdin, kết quả ở dòng "result").
            var streamJson = image != null;
            foreach (var arg in new[] { "-p", "--model", model, "--tools", "", "--no-session-persistence",
                                        "--system-prompt", systemPrompt, "--disable-slash-commands", "--strict-mcp-config" })
                psi.ArgumentList.Add(arg);
            foreach (var arg in streamJson
                         ? new[] { "--input-format", "stream-json", "--output-format", "stream-json", "--verbose" }
                         : new[] { "--output-format", "text" })
                psi.ArgumentList.Add(arg);

            System.Diagnostics.Process process;
            try
            {
                process = System.Diagnostics.Process.Start(psi)!;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                throw new InvalidOperationException("Không tìm thấy lệnh `claude`. Hãy cài Claude Code và đăng nhập (chạy `claude` trong terminal một lần).");
            }

            using (process)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(180));
                try
                {
                    var input = streamJson
                        ? JsonSerializer.Serialize(new
                        {
                            type = "user",
                            message = new
                            {
                                role = "user",
                                content = new object[]
                                {
                                    new { type = "image", source = new { type = "base64", media_type = image!.MediaType, data = image.Base64 } },
                                    new { type = "text", text = prompt }
                                }
                            }
                        }) + "\n"
                        : prompt;
                    await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
                    process.StandardInput.Close();

                    var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                    var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                    await process.WaitForExitAsync(timeout.Token);

                    var output = (await stdout).Trim();
                    if (streamJson) output = ExtractStreamResult(output);
                    if (process.ExitCode != 0 || output.Length == 0)
                    {
                        var err = (await stderr).Trim();
                        throw new InvalidOperationException(err.Length > 0 ? err : output.Length > 0 ? output : $"claude thoát với mã {process.ExitCode}");
                    }
                    return output;
                }
                catch (OperationCanceledException)
                {
                    try { process.Kill(entireProcessTree: true); } catch { /* đã thoát */ }
                    if (ct.IsCancellationRequested) throw;
                    throw new InvalidOperationException("Claude Code không phản hồi sau 3 phút.");
                }
            }
        }

        private static string? _codexPath;

        /// <summary>
        /// Tìm codex.exe: lệnh `codex` trong PATH nếu có, không thì bản đi kèm ứng dụng Codex (thư mục WindowsApps bị chặn liệt kê,
        /// nên hỏi PowerShell vị trí cài đặt của gói OpenAI.Codex).
        /// </summary>
        private static async Task<string> ResolveCodexAsync(CancellationToken ct)
        {
            if (_codexPath != null) return _codexPath;

            try
            {
                using var probe = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("codex", "--version")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
                await probe.WaitForExitAsync(ct);
                if (probe.ExitCode == 0) return _codexPath = "codex";
            }
            catch (System.ComponentModel.Win32Exception) { /* không có trong PATH */ }

            var psi = new System.Diagnostics.ProcessStartInfo("powershell",
                "-NoProfile -Command \"(Get-AppxPackage OpenAI.Codex | Select-Object -First 1).InstallLocation\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            using var ps = System.Diagnostics.Process.Start(psi)!;
            var location = (await ps.StandardOutput.ReadToEndAsync(ct)).Trim();
            await ps.WaitForExitAsync(ct);

            var exe = location.Length > 0 ? Path.Combine(location, "app", "resources", "codex.exe") : "";
            if (exe.Length == 0 || !File.Exists(exe))
                throw new InvalidOperationException("Không tìm thấy Codex. Hãy cài ứng dụng ChatGPT/Codex và đăng nhập bằng tài khoản ChatGPT.");
            return _codexPath = exe;
        }

        /// <summary>
        /// Chạy `codex exec` (ứng dụng Codex) với phiên đăng nhập ChatGPT sẵn có. Prompt gửi qua stdin, ảnh đính kèm bằng -i,
        /// câu trả lời cuối đọc từ file -o. Sandbox chỉ đọc, không lưu phiên, bỏ qua cấu hình/luật của người dùng.
        /// </summary>
        private static async Task<string> GenerateCodexCliAsync(string model, string prompt, AiImage? image, CancellationToken ct)
        {
            var exe = await ResolveCodexAsync(ct);
            var outFile = Path.Combine(Path.GetTempPath(), $"codex-out-{Guid.NewGuid():N}.txt");
            string? imageFile = null;

            var psi = new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetTempPath()
            };
            foreach (var arg in new[] { "exec", "-s", "read-only", "--ephemeral", "--skip-git-repo-check", "--ignore-user-config", "--ignore-rules" })
                psi.ArgumentList.Add(arg);
            if (model.Length > 0 && model != AiProviders.CodexDefaultModel) { psi.ArgumentList.Add("-m"); psi.ArgumentList.Add(model); }
            if (image != null)
            {
                var ext = image.MediaType switch { "image/png" => ".png", "image/webp" => ".webp", "image/gif" => ".gif", _ => ".jpg" };
                imageFile = Path.Combine(Path.GetTempPath(), $"codex-img-{Guid.NewGuid():N}{ext}");
                await File.WriteAllBytesAsync(imageFile, Convert.FromBase64String(image.Base64), ct);
                psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(imageFile);
            }
            psi.ArgumentList.Add("-o"); psi.ArgumentList.Add(outFile);
            psi.ArgumentList.Add("-");   // đọc prompt từ stdin

            try
            {
                System.Diagnostics.Process process;
                try { process = System.Diagnostics.Process.Start(psi)!; }
                catch (System.ComponentModel.Win32Exception ex) { throw new InvalidOperationException("Không chạy được Codex: " + ex.Message); }

                using (process)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(180));
                    try
                    {
                        await process.StandardInput.WriteAsync(("Answer in plain text only. Do not run any commands or use any tools.\n\n" + prompt).AsMemory(), timeout.Token);
                        process.StandardInput.Close();

                        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                        await process.WaitForExitAsync(timeout.Token);
                        await stdout;

                        var answer = File.Exists(outFile) ? (await File.ReadAllTextAsync(outFile, timeout.Token)).Trim() : "";
                        if (process.ExitCode != 0 || answer.Length == 0)
                        {
                            var err = (await stderr).Trim();
                            throw new InvalidOperationException(err.Length > 0 ? err : $"codex thoát với mã {process.ExitCode}");
                        }
                        return answer;
                    }
                    catch (OperationCanceledException)
                    {
                        try { process.Kill(entireProcessTree: true); } catch { /* đã thoát */ }
                        if (ct.IsCancellationRequested) throw;
                        throw new InvalidOperationException("Codex không phản hồi sau 3 phút.");
                    }
                }
            }
            finally
            {
                try { if (File.Exists(outFile)) File.Delete(outFile); } catch { /* bỏ qua */ }
                try { if (imageFile != null && File.Exists(imageFile)) File.Delete(imageFile); } catch { /* bỏ qua */ }
            }
        }

        /// <summary>Đọc từng dòng JSON của stream-json, lấy nội dung ở dòng type = "result" (hoặc ném lỗi nếu CLI báo lỗi).</summary>
        private static string ExtractStreamResult(string output)
        {
            foreach (var line in output.Split('\n'))
            {
                var l = line.Trim();
                if (!l.StartsWith('{')) continue;
                try
                {
                    using var doc = JsonDocument.Parse(l);
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("type", out var type) || type.GetString() != "result") continue;
                    var text = root.TryGetProperty("result", out var r) ? r.GetString() ?? "" : "";
                    if (root.TryGetProperty("is_error", out var isErr) && isErr.ValueKind == JsonValueKind.True)
                        throw new InvalidOperationException(text.Length > 0 ? text : "Claude Code báo lỗi.");
                    return text.Trim();
                }
                catch (JsonException) { /* dòng không phải JSON hợp lệ */ }
            }
            return "";
        }

        private static async Task<string> GenerateGeminiAsync(string apiKey, string model, string prompt, AiImage? image, CancellationToken ct)
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
            var parts = new List<object> { new { text = prompt } };
            if (image != null) parts.Add(new { inline_data = new { mime_type = image.MediaType, data = image.Base64 } });
            var body = JsonSerializer.Serialize(new
            {
                contents = new[] { new { parts } }
            });

            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = Json(body) };
            req.Headers.Add("x-goog-api-key", apiKey);
            var json = await SendAsync(req, ct);

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
                throw new InvalidOperationException("Gemini không trả về kết quả (có thể nội dung bị chặn bởi bộ lọc an toàn).");

            var sb = new StringBuilder();
            foreach (var part in candidates[0].GetProperty("content").GetProperty("parts").EnumerateArray())
                if (part.TryGetProperty("text", out var t)) sb.Append(t.GetString());
            return sb.ToString().Trim();
        }

        private static async Task<string> GenerateClaudeAsync(string apiKey, string model, string prompt, AiImage? image, CancellationToken ct)
        {
            object content = image == null
                ? prompt
                : new object[]
                {
                    new { type = "image", source = new { type = "base64", media_type = image.MediaType, data = image.Base64 } },
                    new { type = "text", text = prompt }
                };
            var body = JsonSerializer.Serialize(new
            {
                model,
                max_tokens = 4096,
                messages = new[] { new { role = "user", content } }
            });

            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages") { Content = Json(body) };
            req.Headers.Add("x-api-key", apiKey);
            req.Headers.Add("anthropic-version", "2023-06-01");
            var json = await SendAsync(req, ct);

            using var doc = JsonDocument.Parse(json);
            var sb = new StringBuilder();
            foreach (var block in doc.RootElement.GetProperty("content").EnumerateArray())
                if (block.TryGetProperty("type", out var type) && type.GetString() == "text")
                    sb.Append(block.GetProperty("text").GetString());
            return sb.ToString().Trim();
        }

        private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

        private static async Task<string> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            using var res = await Http.SendAsync(req, ct);
            var json = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException(ExtractError(json) ?? $"HTTP {(int)res.StatusCode}");
            return json;
        }

        /// <summary>Cả hai API đều trả lỗi dạng {"error": {"message": "..."}}.</summary>
        private static string? ExtractError(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                return doc.RootElement.GetProperty("error").GetProperty("message").GetString();
            }
            catch
            {
                return null;
            }
        }
    }
}
