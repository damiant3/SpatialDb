using Common.Wpf.ViewModels;
using System.Collections.ObjectModel;
////////////////
namespace Spark.ViewModels;

/// <summary>
/// A single trigger word with an enabled toggle. First word defaults to enabled,
/// rest default to disabled. The user toggles them to include/exclude from injection.
/// </summary>
sealed class TriggerWordItem : ObservableObject
{
    bool m_isEnabled;

    public TriggerWordItem(string word, bool isEnabled)
    {
        Word = word.Trim();
        m_isEnabled = isEnabled;
    }

    public string Word { get; }
    public bool IsEnabled
    {
        get => m_isEnabled;
        set => SetField(ref m_isEnabled, value);
    }
}

static class TriggerWordHelper
{
    /// <summary>
    /// Parse a comma-separated trigger word string into toggle items.
    /// First word is enabled, rest disabled.
    /// </summary>
    public static ObservableCollection<TriggerWordItem> Parse(string triggerWords)
    {
        ObservableCollection<TriggerWordItem> items = [];
        if (string.IsNullOrWhiteSpace(triggerWords)) return items;

        string[] words = triggerWords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = 0; i < words.Length; i++)
        {
            if (words[i].Length == 0) continue;
            items.Add(new TriggerWordItem(words[i], i == 0));
        }
        return items;
    }

    /// <summary>
    /// Build the injection string from only the enabled words.
    /// </summary>
    public static string BuildEnabledText(ObservableCollection<TriggerWordItem> items)
    {
        return string.Join(", ", items.Where(w => w.IsEnabled).Select(w => w.Word));
    }
}
