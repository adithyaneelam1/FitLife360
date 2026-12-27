using System;
using FitLife360.Core.Ai;
using FitLife360.Core.Interfaces;

namespace FitLife360.Services.Ai
{
    /// <summary>The one place that knows the providers. AiSettings accepts only the names listed here.</summary>
    public static class AiProviderFactory
    {
        public static IAiProvider Create(AiSettings settings)
        {
            switch (settings.Provider)
            {
                case "Ollama":
                    return new OllamaProvider(settings);
                default:
                    throw new InvalidOperationException("Unknown AI provider.");
            }
        }
    }
}
