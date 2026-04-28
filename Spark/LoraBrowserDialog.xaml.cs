using Spark.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
///////////////////////////////////////////////
namespace Spark;

/// <summary>
/// Browsable LoRA catalog that queries CivitAI for SDXL-compatible LoRAs,
/// shows preview images, and allows one-click install into Forge.
/// </summary>
partial class LoraBrowserDialog : Window
{
    readonly ImageGenerator m_generator;
    readonly LoraService m_loraService;
    readonly CivitAiClient m_civitAi;
    readonly Action<string> m_log;

    /// <summary>Set after a successful install — the VM reads this to auto-select.</summary>
    public string? InstalledLoraName { get; private set; }
    public string? InstalledTriggerWords { get; private set; }

    public LoraBrowserDialog(ImageGenerator generator, LoraService loraService, CivitAiClient civitAi, Action<string> log)
    {
        InitializeComponent();
        m_generator = generator;
        m_loraService = loraService;
        m_civitAi = civitAi;
        m_log = log;
        Owner = Application.Current.MainWindow;
    }

    // ── Search / UI events ──────────────────────────────────────

    void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SearchCivitAI(SearchBox.Text.Trim());
    }

    void OnSearchClick(object sender, RoutedEventArgs e)
        => SearchCivitAI(SearchBox.Text.Trim());

    void OnPopularClick(object sender, RoutedEventArgs e)
        => SearchCivitAI("", sortByDownloads: true);

    void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsList.SelectedItem is LoraSearchResult item)
        {
            string trigger = item.TriggerWords.Length > 0 ? $"  •  Trigger: {item.TriggerWords}" : "";
            StatusLabel.Text = $"Selected: {item.Name}  •  {item.BaseModel}  •  {item.FileName}{trigger}";
        }
    }

    async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LoraSearchResult item } btn) return;

        // Always persist trigger words — even if direct download fails and
        // the user has to download manually via browser, the trigger words
        // will be available when they refresh the LoRA list.
        string loraBaseName = System.IO.Path.GetFileNameWithoutExtension(item.FileName);
        if (item.TriggerWords.Length > 0 && loraBaseName.Length > 0)
            m_loraService.SetTriggerWords(loraBaseName, item.TriggerWords);

        if (string.IsNullOrEmpty(item.DownloadUrl))
        {
            StatusLabel.Text = "No download URL — opening CivitAI page…";
            if (item.TriggerWords.Length > 0)
                StatusLabel.Text += $"  •  Trigger words saved: {item.TriggerWords}";
            OpenModelPage(item);
            return;
        }

        btn.IsEnabled = false;
        btn.Content = "⏳…";
        StatusLabel.Text = $"Downloading {item.Name}…";

        bool ok = await Task.Run(async () =>
        {
            try
            {
                return await m_generator.DownloadLoraAsync(item.DownloadUrl, item.FileName,
                    msg => Dispatcher.Invoke(() =>
                    {
                        StatusLabel.Text = msg;
                        m_log(msg);
                    }));
            }
            catch { return false; }
        });

        if (ok)
        {
            InstalledLoraName = loraBaseName;
            InstalledTriggerWords = item.TriggerWords;
            StatusLabel.Text = $"✓ Installed {item.Name}" +
                (item.TriggerWords.Length > 0 ? $"  •  Trigger words: {item.TriggerWords}" : "");
            m_loraService.LoadLoras(m_log);
            btn.Content = "✓ Done";
        }
        else
        {
            // 401/403 = auth required — fall back to browser
            StatusLabel.Text = "Direct download failed (auth required) — opening CivitAI page…";
            if (item.TriggerWords.Length > 0)
                StatusLabel.Text += $"  •  Trigger words saved: {item.TriggerWords}";
            OpenModelPage(item);
            btn.Content = "🌐 Opened";
            btn.IsEnabled = true;
        }
    }

    static void OpenModelPage(LoraSearchResult item)
    {
        if (item.ModelPageUrl.Length > 0)
        {
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(item.ModelPageUrl) { UseShellExecute = true });
            }
            catch { /* non-fatal */ }
        }
    }

    void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // ── CivitAI API ─────────────────────────────────────────────

    async void SearchCivitAI(string query, bool sortByDownloads = false)
    {
        StatusLabel.Text = "Searching CivitAI…";
        ResultsList.ItemsSource = null;

        List<LoraSearchResult> results = await m_civitAi.SearchLorasAsync(query, sortByDownloads);
        if (results.Count == 0)
        {
            StatusLabel.Text = "No results found.";
            return;
        }

        ResultsList.ItemsSource = results;
        StatusLabel.Text = $"Found {results.Count} LoRAs ({results.Count(r => r.IsSdxlCompatible)} SDXL-compatible)";
    }
}
