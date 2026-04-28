using Common.Wpf.Input;
using Common.Wpf.ViewModels;
using System.Collections.ObjectModel;
using System.Windows.Input;
///////////////////////////////////////////////
namespace Spark.ViewModels;

/// <summary>
/// LoRA state for the right-side detail panel. Shares the available list
/// with the main LoraViewModel but maintains independent selection and weight.
/// </summary>
sealed class DetailLoraViewModel : ObservableObject
{
    readonly LoraService m_loraService;
    readonly LogViewModel m_log;
    string m_selectedLora = "Loading…";
    double m_loraWeight = 0.8;
    string m_loraTriggerWords = "";
    string m_loraUrl = "";
    ObservableCollection<TriggerWordItem> m_triggerWordItems = new();

    public DetailLoraViewModel(LoraService loraService, LogViewModel log)
    {
        m_loraService = loraService;
        m_log = log;

        RefreshLorasCommand = new RelayCommand(_ => m_loraService.LoadLoras(m_log.Log));
        BrowseLoraSiteCommand = new RelayCommand(_ => BrowseLoras());
        DownloadLoraCommand = new RelayCommand(_ => m_loraService.DownloadLora(m_loraUrl, m_log.Log), _ => m_loraUrl.Length > 0);
        InjectTriggerWordsCommand = new RelayCommand(_ => InjectTriggerWords(), _ => m_loraTriggerWords.Length > 0);

        m_loraService.LorasReloaded += OnLorasReloaded;
    }

    public ObservableCollection<string> AvailableLoras => m_loraService.AvailableLoras;

    public string SelectedLora
    {
        get => m_selectedLora;
        set
        {
            value ??= "(none)";
            if (!SetField(ref m_selectedLora, value)) return;
            LoraTriggerWords = m_loraService.GetTriggerWords(value);
            RebuildTriggerWordItems();
        }
    }

    public double LoraWeight
    {
        get => m_loraWeight;
        set => SetField(ref m_loraWeight, Math.Clamp(value, 0, 2));
    }

    public string LoraUrl { get => m_loraUrl; set => SetField(ref m_loraUrl, value); }

    public string LoraTriggerWords
    {
        get => m_loraTriggerWords;
        set { SetField(ref m_loraTriggerWords, value); OnPropertyChanged(nameof(HasLoraTriggerWords)); }
    }
    public bool HasLoraTriggerWords => m_loraTriggerWords.Length > 0;

    public ObservableCollection<TriggerWordItem> TriggerWordItems
    {
        get => m_triggerWordItems;
        private set => SetField(ref m_triggerWordItems, value);
    }

    public ICommand RefreshLorasCommand { get; }
    public ICommand BrowseLoraSiteCommand { get; }
    public ICommand DownloadLoraCommand { get; }
    public ICommand InjectTriggerWordsCommand { get; }

    public event Action<string>? TriggerWordsInjected;

    public string? BuildLoraTag()
    {
        if (m_selectedLora == "(none)" || m_selectedLora.Length == 0) return null;
        return $"<lora:{m_selectedLora}:{m_loraWeight:F1}>";
    }

    void BrowseLoras()
    {
        (string? loraName, string? triggerWords) = m_loraService.BrowseAndInstall(m_log.Log);
        if (loraName is null) return;

        if (AvailableLoras.Contains(loraName))
        {
            SelectedLora = loraName;
            OnPropertyChanged(nameof(SelectedLora));
        }
        if (triggerWords is { Length: > 0 })
            InjectTriggerWords();
    }

    void InjectTriggerWords()
    {
        string tw = TriggerWordHelper.BuildEnabledText(m_triggerWordItems);
        if (tw.Length == 0) return;
        TriggerWordsInjected?.Invoke(tw);
        m_log.Log($"LoRA trigger words injected: {tw}");
    }

    void OnLorasReloaded()
    {
        string previous = m_selectedLora;
        if (m_loraService.AvailableLoras.Contains(previous))
        {
            OnPropertyChanged(nameof(SelectedLora));
            LoraTriggerWords = m_loraService.GetTriggerWords(previous);
            RebuildTriggerWordItems();
        }
        else
        {
            SelectedLora = "(none)";
        }
    }

    void RebuildTriggerWordItems()
    {
        TriggerWordItems = TriggerWordHelper.Parse(m_loraTriggerWords);
    }
}
