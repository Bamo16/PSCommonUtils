using System.Collections;
using System.Management.Automation.Language;

namespace PSCommonUtils.Internal;

public class VocalPresetCompleter : IArgumentCompleter
{
    public IEnumerable<CompletionResult> CompleteArgument(
        string commandName,
        string parameterName,
        string wordToComplete,
        CommandAst commandAst,
        IDictionary fakeBoundParameters
    ) =>
        PresetCompleterHelper.Complete(
            PresetLoader.LoadVocalPresets(),
            wordToComplete,
            parameterName,
            commandAst
        );
}

public class InstrumentalPresetCompleter : IArgumentCompleter
{
    public IEnumerable<CompletionResult> CompleteArgument(
        string commandName,
        string parameterName,
        string wordToComplete,
        CommandAst commandAst,
        IDictionary fakeBoundParameters
    ) =>
        PresetCompleterHelper.Complete(
            PresetLoader.LoadInstrumentalPresets(),
            wordToComplete,
            parameterName,
            commandAst
        );
}

file static class PresetCompleterHelper
{
    internal static IEnumerable<CompletionResult> Complete(
        IReadOnlyList<PresetInfo> presets,
        string wordToComplete,
        string parameterName,
        CommandAst commandAst
    )
    {
        var already = GetAlreadySelected(commandAst, parameterName, wordToComplete);

        return presets
            .Where(p =>
                p.Id.StartsWith(wordToComplete, StringComparison.OrdinalIgnoreCase)
                && !already.Contains(p.Id)
            )
            .Select(p => new CompletionResult(
                p.Id,
                p.Id,
                CompletionResultType.ParameterValue,
                p.Description
            ));
    }

    private static HashSet<string> GetAlreadySelected(
        CommandAst commandAst,
        string parameterName,
        string wordToComplete
    )
    {
        if (commandAst is not { CommandElements: { } elements })
        {
            return [];
        }

        for (var i = 0; i < elements.Count - 1; i++)
        {
            if (elements[i] is not CommandParameterAst param)
                continue;
            if (!param.ParameterName.Equals(parameterName, StringComparison.OrdinalIgnoreCase))
                continue;

            List<string> values = elements[i + 1] switch
            {
                ArrayLiteralAst { Elements: { } multi } =>
                [
                    .. multi.OfType<StringConstantExpressionAst>().Select(s => s.Value),
                ],
                StringConstantExpressionAst { Value: { } single } => [single],
                _ => [],
            };

            // Remove one occurrence of wordToComplete — that's the token currently being typed
            if (!string.IsNullOrEmpty(wordToComplete))
            {
                var idx = values.FindIndex(v =>
                    v.Equals(wordToComplete, StringComparison.OrdinalIgnoreCase)
                );
                if (idx >= 0)
                    values.RemoveAt(idx);
            }

            return new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);
        }

        return [];
    }
}
