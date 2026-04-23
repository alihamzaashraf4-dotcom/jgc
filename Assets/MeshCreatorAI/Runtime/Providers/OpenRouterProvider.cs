using System.Collections.Generic;
using System.Threading.Tasks;

namespace MeshCreatorAI.Providers
{
    public class OpenRouterProvider : ILLMProvider
    {
        public const string Endpoint = "https://openrouter.ai/api/v1/chat/completions";

        public static readonly string[] DefaultModels =
        {
            "openrouter/auto",
            "openai/gpt-4o-mini",
            "openai/gpt-4o",
            "anthropic/claude-3.5-sonnet",
            "anthropic/claude-sonnet-4.5",
            "google/gemini-2.5-flash",
            "google/gemini-2.5-pro",
            "meta-llama/llama-3.3-70b-instruct",
            "qwen/qwen-2.5-vl-72b-instruct",
            "mistralai/mistral-large"
        };

        private readonly OpenAICompatibleClient _client;

        public OpenRouterProvider(string apiKey)
        {
            // OpenRouter asks for these attribution headers. They are optional but improve ranking.
            var headers = new Dictionary<string, string>
            {
                { "HTTP-Referer", "https://github.com/alihamzaashraf4-dotcom/jgc" },
                { "X-Title", "Unity MeshCreatorAI" }
            };
            _client = new OpenAICompatibleClient(Endpoint, apiKey, headers);
        }

        public string DisplayName => "OpenRouter";

        public Task<string> GenerateSceneSpecAsync(string model, string systemPrompt, string userPrompt, byte[] imagePng)
        {
            return _client.CompleteAsync(model, systemPrompt, userPrompt, imagePng);
        }
    }
}
