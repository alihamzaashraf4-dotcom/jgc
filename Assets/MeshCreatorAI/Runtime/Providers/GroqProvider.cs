using System.Threading.Tasks;

namespace MeshCreatorAI.Providers
{
    public class GroqProvider : ILLMProvider
    {
        public const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";

        /// <summary>
        /// Pre-populated model IDs that Groq hosts. The Editor window also allows a custom ID,
        /// so this list can go stale without blocking users.
        /// </summary>
        public static readonly string[] DefaultModels =
        {
            "llama-3.3-70b-versatile",
            "llama-3.1-70b-versatile",
            "llama-3.1-8b-instant",
            "meta-llama/llama-4-scout-17b-16e-instruct",
            "meta-llama/llama-4-maverick-17b-128e-instruct",
            "mixtral-8x7b-32768",
            "gemma2-9b-it"
        };

        private readonly OpenAICompatibleClient _client;

        public GroqProvider(string apiKey)
        {
            _client = new OpenAICompatibleClient(Endpoint, apiKey);
        }

        public string DisplayName => "Groq";

        public Task<string> GenerateSceneSpecAsync(string model, string systemPrompt, string userPrompt, byte[] imagePng)
        {
            return _client.CompleteAsync(model, systemPrompt, userPrompt, imagePng);
        }
    }
}
