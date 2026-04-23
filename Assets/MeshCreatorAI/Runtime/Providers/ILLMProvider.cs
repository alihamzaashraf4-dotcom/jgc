using System.Threading.Tasks;

namespace MeshCreatorAI.Providers
{
    public interface ILLMProvider
    {
        string DisplayName { get; }
        /// <summary>
        /// Sends a chat-completion request and returns the raw assistant content
        /// (expected to be a JSON object matching <see cref="SceneSpec"/>).
        /// </summary>
        /// <param name="imagePng">Optional PNG-encoded image bytes for vision models.</param>
        Task<string> GenerateSceneSpecAsync(string model, string systemPrompt, string userPrompt, byte[] imagePng);
    }
}
