using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace MeshCreatorAI.Providers
{
    /// <summary>
    /// Minimal OpenAI-compatible chat completions client. Uses
    /// <see cref="UnityWebRequest"/> so no extra assembly reference (System.Net.Http)
    /// is required. Handles:
    /// - Bearer auth
    /// - JSON-only response format
    /// - Optional vision via an inline data-URL image in the user message content array
    /// - Basic string content extraction from the response
    /// </summary>
    public class OpenAICompatibleClient
    {
        private readonly string _endpoint;
        private readonly string _apiKey;
        private readonly IReadOnlyDictionary<string, string> _extraHeaders;

        public OpenAICompatibleClient(string endpoint, string apiKey,
            IReadOnlyDictionary<string, string> extraHeaders = null)
        {
            if (string.IsNullOrWhiteSpace(endpoint)) throw new ArgumentException("endpoint required");
            if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("apiKey required");
            _endpoint = endpoint;
            _apiKey = apiKey;
            _extraHeaders = extraHeaders ?? new Dictionary<string, string>();
        }

        public async Task<string> CompleteAsync(string model, string systemPrompt, string userPrompt, byte[] imagePng)
        {
            string payload = BuildPayload(model, systemPrompt, userPrompt, imagePng);
            byte[] body = Encoding.UTF8.GetBytes(payload);

            using var uwr = new UnityWebRequest(_endpoint, UnityWebRequest.kHttpVerbPOST);
            uwr.uploadHandler = new UploadHandlerRaw(body) { contentType = "application/json" };
            uwr.downloadHandler = new DownloadHandlerBuffer();
            uwr.SetRequestHeader("Content-Type", "application/json");
            uwr.SetRequestHeader("Authorization", "Bearer " + _apiKey);
            foreach (var kv in _extraHeaders)
            {
                uwr.SetRequestHeader(kv.Key, kv.Value);
            }
            uwr.timeout = 180;

            await uwr.SendWebRequest();

            string respText = uwr.downloadHandler != null ? uwr.downloadHandler.text : string.Empty;
            if (uwr.result != UnityWebRequest.Result.Success)
            {
                throw new InvalidOperationException(
                    $"LLM request failed ({(long)uwr.responseCode} {uwr.error}): {respText}");
            }

            return ExtractFirstContent(respText);
        }

        private static string BuildPayload(string model, string systemPrompt, string userPrompt, byte[] imagePng)
        {
            var sb = new StringBuilder(1024);
            sb.Append('{');
            sb.Append("\"model\":").Append(JsonString(model)).Append(',');
            sb.Append("\"temperature\":0.2,");
            sb.Append("\"response_format\":{\"type\":\"json_object\"},");
            sb.Append("\"messages\":[");
            sb.Append("{\"role\":\"system\",\"content\":").Append(JsonString(systemPrompt)).Append("},");
            sb.Append("{\"role\":\"user\",\"content\":").Append(BuildUserContent(userPrompt, imagePng));
            sb.Append("}]}");
            return sb.ToString();
        }

        private static string BuildUserContent(string prompt, byte[] imagePng)
        {
            if (imagePng == null || imagePng.Length == 0)
            {
                return JsonString(prompt);
            }

            string base64 = Convert.ToBase64String(imagePng);
            var sb = new StringBuilder(base64.Length + 256);
            sb.Append('[');
            sb.Append("{\"type\":\"text\",\"text\":").Append(JsonString(prompt)).Append("},");
            sb.Append("{\"type\":\"image_url\",\"image_url\":{\"url\":\"data:image/png;base64,")
              .Append(base64)
              .Append("\"}}");
            sb.Append(']');
            return sb.ToString();
        }

        /// <summary>
        /// Scans the response JSON for the first "content":"..." string and returns the
        /// unescaped value. Avoids pulling in a full JSON parser just to read one field.
        /// </summary>
        private static string ExtractFirstContent(string respJson)
        {
            const string key = "\"content\"";
            int idx = respJson.IndexOf(key, StringComparison.Ordinal);
            while (idx >= 0)
            {
                int colon = respJson.IndexOf(':', idx + key.Length);
                if (colon < 0) break;

                int i = colon + 1;
                while (i < respJson.Length && char.IsWhiteSpace(respJson[i])) i++;
                if (i < respJson.Length && respJson[i] == '"')
                {
                    return ReadJsonString(respJson, i);
                }
                idx = respJson.IndexOf(key, i, StringComparison.Ordinal);
            }
            throw new InvalidOperationException("No assistant content found in response: " + respJson);
        }

        private static string ReadJsonString(string s, int startQuote)
        {
            var sb = new StringBuilder();
            int i = startQuote + 1;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    switch (n)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 5 < s.Length)
                            {
                                sb.Append((char)Convert.ToInt32(s.Substring(i + 2, 4), 16));
                                i += 4;
                            }
                            break;
                        default: sb.Append(n); break;
                    }
                    i += 2;
                    continue;
                }
                if (c == '"')
                {
                    return sb.ToString();
                }
                sb.Append(c);
                i++;
            }
            throw new InvalidOperationException("Unterminated JSON string in response.");
        }

        private static string JsonString(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.AppendFormat("\\u{0:X4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }

    /// <summary>
    /// Minimal awaiter so we can <c>await</c> <see cref="UnityWebRequest.SendWebRequest"/>
    /// without pulling in UniTask or custom coroutines.
    /// </summary>
    public readonly struct UnityWebRequestAwaiter : INotifyCompletion
    {
        private readonly UnityWebRequestAsyncOperation _op;

        public UnityWebRequestAwaiter(UnityWebRequestAsyncOperation op) => _op = op;

        public bool IsCompleted => _op.isDone;

        public void OnCompleted(Action continuation)
        {
            if (_op.isDone) continuation();
            else _op.completed += _ => continuation();
        }

        public void GetResult() { }
    }

    public static class UnityWebRequestAwaitExtensions
    {
        public static UnityWebRequestAwaiter GetAwaiter(this UnityWebRequestAsyncOperation op)
            => new UnityWebRequestAwaiter(op);
    }
}
