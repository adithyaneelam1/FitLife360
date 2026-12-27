using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Interfaces;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FitLife360.Services.Ai
{
    /// <summary>Talks to Ollama (POST /api/chat), which answers with one JSON object per line.</summary>
    public sealed class OllamaProvider : IAiProvider
    {
        private readonly AiSettings _settings;
        private readonly HttpClient _http;

        /// <param name="handler">Only for tests.</param>
        public OllamaProvider(AiSettings settings, HttpMessageHandler handler = null)
        {
            _settings = settings;

            // No proxy and no redirects: questions go to the configured address and nowhere else.
            _http = new HttpClient(handler ?? new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                BaseAddress = settings.BaseUrl,
                Timeout = Timeout.InfiniteTimeSpan // ChatAsync has its own two limits
            };
        }

        public bool IsLocal => _settings.BaseUrl.IsLoopback;

        public async Task<AiResponse> ChatAsync(AiRequest request, Func<string, Task> onText, CancellationToken cancel)
        {
            var response = new AiResponse();
            var text = new StringBuilder();
            var clock = Stopwatch.StartNew();
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                limit.CancelAfter(_settings.FirstTextTimeout);
                try
                {
                    response.Error = await ReadAnswerAsync(request, response, text, onText, limit, clock);
                }
                catch (Exception ex) when (ex is OperationCanceledException || ex is HttpRequestException || ex is IOException || ex is WebException || ex is ObjectDisposedException || ex is JsonException)
                {
                    // Aborting a request surfaces as any of these, so the reason comes from the tokens.
                    response.Error = cancel.IsCancellationRequested ? AiErrorKind.Cancelled
                        : limit.IsCancellationRequested ? AiErrorKind.Timeout
                        : text.Length > 0 || ex is JsonException ? AiErrorKind.BadResponse
                        : AiErrorKind.Unavailable;
                }
            }

            response.Text = text.ToString();
            return response;
        }

        private async Task<AiErrorKind> ReadAnswerAsync(AiRequest request, AiResponse response, StringBuilder text, Func<string, Task> onText, CancellationTokenSource limit, Stopwatch clock)
        {
            using (var message = new HttpRequestMessage(HttpMethod.Post, "api/chat") { Content = new StringContent(Body(request), Encoding.UTF8, "application/json") })
            using (var reply = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token))
            {
                if (!reply.IsSuccessStatusCode)
                {
                    return reply.StatusCode == HttpStatusCode.NotFound ? AiErrorKind.ModelMissing
                        : reply.StatusCode == HttpStatusCode.ServiceUnavailable ? AiErrorKind.Busy
                        : AiErrorKind.BadResponse;
                }

                // A read cannot be cancelled in .NET Framework; closing the reply ends it.
                using (limit.Token.Register(reply.Dispose))
                using (var reader = new StreamReader(await reply.Content.ReadAsStreamAsync(), Encoding.UTF8))
                {
                    string line;
                    while ((line = await reader.ReadLineAsync()) != null)
                    {
                        limit.Token.ThrowIfCancellationRequested();
                        if (line.Length == 0)
                        {
                            continue;
                        }

                        var part = JObject.Parse(line);
                        if (part["error"] != null)
                        {
                            return AiErrorKind.BadResponse;
                        }

                        var piece = (string)part.SelectToken("message.content");
                        if (!string.IsNullOrEmpty(piece))
                        {
                            if (text.Length == 0)
                            {
                                var left = _settings.TotalTimeout - clock.Elapsed;
                                limit.CancelAfter(left > TimeSpan.Zero ? left : TimeSpan.Zero);
                            }

                            text.Append(piece);
                            await onText(piece);
                        }

                        if ((bool?)part["done"] == true)
                        {
                            response.WasCutOff = (string)part["done_reason"] == "length";
                            response.PromptTokens = (int?)part["prompt_eval_count"] ?? 0;
                            response.AnswerTokens = (int?)part["eval_count"] ?? 0;
                            return text.Length == 0 ? AiErrorKind.BadResponse : AiErrorKind.None;
                        }
                    }

                    limit.Token.ThrowIfCancellationRequested();
                    return AiErrorKind.BadResponse; // the reply ended without its last line
                }
            }
        }

        private string Body(AiRequest request)
        {
            return JsonConvert.SerializeObject(new
            {
                model = _settings.Model,
                messages = request.Messages.Select(m => new { role = m.Role.ToString().ToLowerInvariant(), content = m.Content }),
                stream = true,
                think = false,
                keep_alive = _settings.KeepAlive,
                options = new { num_ctx = _settings.ContextTokens, num_predict = _settings.MaxAnswerTokens, temperature = 0.4 }
            });
        }
    }
}
