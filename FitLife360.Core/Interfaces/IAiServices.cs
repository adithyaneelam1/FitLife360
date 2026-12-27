using System;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Security;

namespace FitLife360.Core.Interfaces
{
    /// <summary>One AI service, local or in the cloud. Failures are results, not exceptions.</summary>
    public interface IAiProvider
    {
        /// <summary>Runs on this computer, so nothing leaves it.</summary>
        bool IsLocal { get; }

        /// <param name="onText">Receives each piece of the answer as it arrives.</param>
        Task<AiResponse> ChatAsync(AiRequest request, Func<string, Task> onText, CancellationToken cancel);
    }

    /// <summary>One topic of the assistant: its instructions and the facts it may use.</summary>
    public interface IAiModule
    {
        /// <summary>Short name for the log.</summary>
        string Key { get; }

        /// <param name="languages">English names of the languages that are switched on.</param>
        string InstructionsFor(string languages);

        /// <summary>Reads only through services that receive the actor. Never returns names or ids.</summary>
        Task<AiContext> GetContextAsync(AiQuestion question, Actor actor);
    }
}
