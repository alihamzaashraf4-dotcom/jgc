using System;
using System.Threading.Tasks;
using MeshCreatorAI.Providers;
using UnityEditor;
using UnityEngine;

namespace MeshCreatorAI.EditorUI
{
    /// <summary>
    /// Main Editor UI for MeshCreatorAI. Open via <c>Window/MeshCreatorAI</c>.
    /// </summary>
    public class MeshCreatorAIWindow : EditorWindow
    {
        private enum GenerationMode { TextToMesh, ImageToMesh }
        private enum ProviderKind { Groq, OpenRouter }

        private GenerationMode _mode;
        private ProviderKind _provider;
        private int _modelIndex;
        private string _customModel = string.Empty;
        private string _textPrompt = "A small 2-room cottage, 8x6m footprint, pitched roof, 1 front door, 2 windows.";
        private string _imageGuidance = string.Empty;
        private Texture2D _image;
        private string _status = "Idle";
        private bool _busy;
        private Vector2 _scroll;
        private string _lastJson = string.Empty;
        private bool _showJson;

        [MenuItem("Window/MeshCreatorAI")]
        public static void ShowWindow()
        {
            var w = GetWindow<MeshCreatorAIWindow>("MeshCreatorAI");
            w.minSize = new Vector2(440, 560);
            w.Show();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("MeshCreatorAI", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generate a Unity mesh from a text prompt or image. The LLM returns a SceneSpec " +
                "(rooms + exterior) that is built procedurally — walls have thickness so both the " +
                "inside and outside faces are visible.",
                MessageType.Info);

            EditorGUILayout.Space();
            _mode = (GenerationMode)EditorGUILayout.EnumPopup("Mode", _mode);
            _provider = (ProviderKind)EditorGUILayout.EnumPopup("Provider", _provider);

            DrawModelSelector();

            EditorGUILayout.Space();
            DrawApiKeyField();

            EditorGUILayout.Space();
            if (_mode == GenerationMode.TextToMesh)
            {
                EditorGUILayout.LabelField("Text Prompt", EditorStyles.boldLabel);
                _textPrompt = EditorGUILayout.TextArea(_textPrompt, GUILayout.MinHeight(90));
            }
            else
            {
                _image = (Texture2D)EditorGUILayout.ObjectField(
                    "Image (PNG/JPG asset)", _image, typeof(Texture2D), false);
                EditorGUILayout.LabelField("Guidance (optional)", EditorStyles.boldLabel);
                _imageGuidance = EditorGUILayout.TextArea(_imageGuidance, GUILayout.MinHeight(60));
                EditorGUILayout.HelpBox(
                    "Image mode requires a vision-capable model. Good picks:\n" +
                    " - Groq: meta-llama/llama-4-scout-17b-16e-instruct\n" +
                    " - OpenRouter: openai/gpt-4o, google/gemini-2.5-pro, qwen/qwen-2.5-vl-72b-instruct",
                    MessageType.None);
            }

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(_busy))
            {
                if (GUILayout.Button(_busy ? "Generating..." : "Generate Mesh", GUILayout.Height(32)))
                {
                    _ = GenerateAsync();
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(_status ?? "Idle", MessageType.None);

            if (!string.IsNullOrEmpty(_lastJson))
            {
                _showJson = EditorGUILayout.Foldout(_showJson, "Last SceneSpec JSON");
                if (_showJson)
                {
                    EditorGUILayout.TextArea(_lastJson, GUILayout.MinHeight(120));
                    if (GUILayout.Button("Copy JSON"))
                    {
                        EditorGUIUtility.systemCopyBuffer = _lastJson;
                    }
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawModelSelector()
        {
            string[] models = _provider == ProviderKind.Groq
                ? GroqProvider.DefaultModels
                : OpenRouterProvider.DefaultModels;

            var options = new string[models.Length + 1];
            Array.Copy(models, options, models.Length);
            options[models.Length] = "(custom)";

            _modelIndex = Mathf.Clamp(_modelIndex, 0, models.Length);
            _modelIndex = EditorGUILayout.Popup("Model", _modelIndex, options);
            if (_modelIndex == models.Length)
            {
                _customModel = EditorGUILayout.TextField("Custom Model ID", _customModel);
            }
        }

        private string ApiKeyPref =>
            _provider == ProviderKind.Groq ? Settings.GroqApiKeyPref : Settings.OpenRouterApiKeyPref;

        private void DrawApiKeyField()
        {
            string key = EditorPrefs.GetString(ApiKeyPref, string.Empty);
            string newKey = EditorGUILayout.PasswordField(_provider + " API Key", key);
            if (newKey != key)
            {
                EditorPrefs.SetString(ApiKeyPref, newKey);
            }
            EditorGUILayout.HelpBox(
                "Stored in EditorPrefs (per-user, per-machine). Never committed to your repo.",
                MessageType.None);
        }

        private string GetSelectedModel()
        {
            string[] models = _provider == ProviderKind.Groq
                ? GroqProvider.DefaultModels
                : OpenRouterProvider.DefaultModels;
            return _modelIndex == models.Length ? _customModel : models[_modelIndex];
        }

        private async Task GenerateAsync()
        {
            _busy = true;
            _status = "Preparing request...";
            Repaint();
            try
            {
                string apiKey = EditorPrefs.GetString(ApiKeyPref, string.Empty);
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    throw new InvalidOperationException($"{_provider} API key is empty. Enter it above.");
                }

                string model = GetSelectedModel();
                if (string.IsNullOrWhiteSpace(model))
                {
                    throw new InvalidOperationException("Select or enter a model ID.");
                }

                ILLMProvider llm = _provider == ProviderKind.Groq
                    ? (ILLMProvider)new GroqProvider(apiKey)
                    : new OpenRouterProvider(apiKey);

                byte[] imagePng = null;
                string modeStr = "text";
                string prompt = _textPrompt ?? string.Empty;
                if (_mode == GenerationMode.ImageToMesh)
                {
                    if (_image == null)
                    {
                        throw new InvalidOperationException("Select a Texture2D asset for image mode.");
                    }
                    imagePng = ReadTextureAsPng(_image);
                    prompt = _imageGuidance ?? string.Empty;
                    modeStr = "image";
                }

                _status = $"Calling {_provider} ({model})...";
                Repaint();

                string userPrompt = PromptTemplates.BuildUserPrompt(modeStr, prompt);
                string json = await llm.GenerateSceneSpecAsync(model, PromptTemplates.SystemPrompt, userPrompt, imagePng);

                _lastJson = json ?? string.Empty;
                _status = "Parsing SceneSpec...";
                Repaint();

                string clean = StripCodeFences(json);
                SceneSpec spec;
                try
                {
                    spec = JsonUtility.FromJson<SceneSpec>(clean);
                }
                catch (Exception e)
                {
                    throw new InvalidOperationException(
                        "Failed to parse JSON returned by model. " +
                        "Try a more capable model or simplify the prompt.\n\nRaw: " + clean, e);
                }
                if (spec == null)
                {
                    throw new InvalidOperationException("Model returned empty/invalid JSON: " + clean);
                }

                _status = "Building mesh...";
                Repaint();

                var root = ProceduralMeshBuilder.Build(spec, null);
                Undo.RegisterCreatedObjectUndo(root, "MeshCreatorAI Generate");
                Selection.activeObject = root;
                SceneView.lastActiveSceneView?.FrameSelected();

                _status = $"Done. Generated '{root.name}'. " +
                          $"Rooms: {(spec.rooms?.Length ?? 0)}, details: {(spec.details?.Length ?? 0)}.";
            }
            catch (Exception e)
            {
                _status = "Error: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                _busy = false;
                Repaint();
            }
        }

        private static byte[] ReadTextureAsPng(Texture2D tex)
        {
            if (tex.isReadable)
            {
                return tex.EncodeToPNG();
            }

            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            copy.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var bytes = copy.EncodeToPNG();
            DestroyImmediate(copy);
            return bytes;
        }

        private static string StripCodeFences(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            s = s.Trim();
            if (s.StartsWith("```"))
            {
                int newline = s.IndexOf('\n');
                if (newline >= 0) s = s.Substring(newline + 1);
                if (s.EndsWith("```")) s = s.Substring(0, s.Length - 3);
            }
            return s.Trim();
        }
    }

    public static class Settings
    {
        public const string GroqApiKeyPref = "MeshCreatorAI.GroqApiKey";
        public const string OpenRouterApiKeyPref = "MeshCreatorAI.OpenRouterApiKey";
    }
}
