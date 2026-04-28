using Common.Wpf.ViewModels;
///////////////////////////////////////////////
namespace Spark.ViewModels;

sealed class GenerationSettingsViewModel : ObservableObject
{
    int m_width = 1344;
    int m_height = 768;
    int m_steps = 20;
    double m_cfgScale = 7.0;
    string m_sampler = "DPM++ 2M SDE";
    string m_scheduler = "karras";
    long m_seed = -1;
    int m_runsPerPrompt = 1;
    string m_refinePreset = "none";
    bool m_usePreferences;
    bool m_creativeMode;
    bool m_injectStoryContext = true;
    string m_selectedResolution = "";
    bool m_useCustomSize;

    public int Width { get => m_width; set => SetField(ref m_width, value); }
    public int Height { get => m_height; set => SetField(ref m_height, value); }
    public int Steps { get => m_steps; set => SetField(ref m_steps, value); }
    public double CfgScale { get => m_cfgScale; set => SetField(ref m_cfgScale, value); }
    public string Sampler { get => m_sampler; set => SetField(ref m_sampler, value); }
    public string Scheduler { get => m_scheduler; set => SetField(ref m_scheduler, value); }
    public long Seed { get => m_seed; set => SetField(ref m_seed, value); }
    public int RunsPerPrompt { get => m_runsPerPrompt; set => SetField(ref m_runsPerPrompt, Math.Max(1, value)); }
    public string RefinePreset { get => m_refinePreset; set => SetField(ref m_refinePreset, value); }
    public bool UsePreferences { get => m_usePreferences; set => SetField(ref m_usePreferences, value); }
    public bool CreativeMode { get => m_creativeMode; set => SetField(ref m_creativeMode, value); }
    public bool InjectStoryContext { get => m_injectStoryContext; set => SetField(ref m_injectStoryContext, value); }

    public bool UseCustomSize
    {
        get => m_useCustomSize;
        set => SetField(ref m_useCustomSize, value);
    }

    public string SelectedResolution
    {
        get => m_selectedResolution;
        set
        {
            if (!SetField(ref m_selectedResolution, value)) return;
            if (value == "Custom…") { UseCustomSize = true; return; }
            // Parse "WxH  label" format
            string[] parts = value.Split([' ', '×', 'x'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && int.TryParse(parts[0], out int w)
                && int.TryParse(parts[1], out int h))
            {
                Width = w;
                Height = h;
                UseCustomSize = false;
            }
        }
    }

    string[] m_resolutionChoices = BuildResolutionChoices(ModelFamily.SdXl);
    string m_modelHint = "SDXL (default)";

    public string[] ResolutionChoices
    {
        get => m_resolutionChoices;
        private set => SetField(ref m_resolutionChoices, value);
    }

    public string ModelHint
    {
        get => m_modelHint;
        private set => SetField(ref m_modelHint, value);
    }

    public string[] Samplers { get; } =
    [
        "DPM++ 2M SDE", "DPM++ 2M", "DPM++ SDE", "DPM++ 2M SDE Heun",
        "DPM++ 3M SDE", "Euler a", "Euler", "DDIM", "UniPC", "Heun", "LMS",
    ];
    public string[] Schedulers { get; } =
    [
        "karras", "automatic", "exponential", "polyexponential",
        "sgm_uniform", "normal", "simple", "ddim", "beta",
    ];
    public string[] RefinePresets { get; } = Spark.RefinePresets.Names;

    /// <summary>Apply project default settings if present.</summary>
    public void ApplyDefaults(ProjectSettings? ds)
    {
        if (ds is null) return;
        if (ds.Width.HasValue) m_width = ds.Width.Value;
        if (ds.Height.HasValue) m_height = ds.Height.Value;
        if (ds.Steps.HasValue) m_steps = ds.Steps.Value;
        if (ds.CfgScale.HasValue) m_cfgScale = ds.CfgScale.Value;
        if (ds.Sampler is not null) m_sampler = ds.Sampler;
        if (ds.Scheduler is not null) m_scheduler = ds.Scheduler;
    }

    public ImageGeneratorSettings ToSettings() => new()
    {
        Width = m_width, Height = m_height, Steps = m_steps,
        CfgScale = m_cfgScale, Sampler = m_sampler, Scheduler = m_scheduler, Seed = m_seed,
    };

    /// <summary>
    /// Called when the SD checkpoint name is discovered via probe.
    /// Detects the model family and updates recommended resolutions.
    /// </summary>
    public void ApplyModelInfo(string checkpointName)
    {
        ModelFamily family = DetectModelFamily(checkpointName);
        ModelHint = family switch
        {
            ModelFamily.Sd15 => $"SD 1.5 — optimized for 512px ({checkpointName})",
            ModelFamily.SdXl => $"SDXL — optimized for 1024px ({checkpointName})",
            ModelFamily.Flux => $"FLUX — optimized for 1024px ({checkpointName})",
            _ => $"Unknown model ({checkpointName}) — using SDXL sizes",
        };
        ResolutionChoices = BuildResolutionChoices(family);

        // Default to smallest good resolution for this model if the user hasn't customized
        if (!m_useCustomSize && ResolutionChoices.Length > 0)
            SelectedResolution = ResolutionChoices[0];
    }

    enum ModelFamily { Unknown, Sd15, SdXl, Flux }

    static ModelFamily DetectModelFamily(string name)
    {
        string lower = name.ToLowerInvariant();
        if (lower.Contains("flux")) return ModelFamily.Flux;
        if (lower.Contains("sdxl") || lower.Contains("sd_xl") ||
            lower.Contains("pony") || lower.Contains("illustrious") ||
            lower.Contains("animagine") || lower.Contains("juggernaut"))
            return ModelFamily.SdXl;
        if (lower.Contains("sd15") || lower.Contains("sd1.5") || lower.Contains("v1-5") ||
            lower.Contains("dreamshaper") || lower.Contains("realistic") ||
            lower.Contains("deliberate") || lower.Contains("anything"))
            return ModelFamily.Sd15;
        // Default to SDXL for unknown models (most modern checkpoints)
        return ModelFamily.SdXl;
    }

    static string[] BuildResolutionChoices(ModelFamily family)
    {
        return family switch
        {
            ModelFamily.Sd15 =>
            [
                "512 × 768  (2:3 Portrait)",
                "768 × 512  (3:2 Landscape)",
                "512 × 512  (1:1 Square)",
                "640 × 960  (2:3 Large)",
                "960 × 640  (3:2 Large)",
                "Custom…",
            ],
            ModelFamily.Flux =>
            [
                "1024 × 1024  (1:1 Square)",
                "1344 × 768   (16:9 Landscape)",
                "768 × 1344   (9:16 Portrait)",
                "1216 × 832   (3:2 Landscape)",
                "832 × 1216   (2:3 Portrait)",
                "Custom…",
            ],
            _ => // SDXL and Unknown
            [
                "1024 × 1024  (1:1 Square)",
                "1344 × 768   (16:9 Landscape)",
                "768 × 1344   (9:16 Portrait)",
                "1216 × 832   (3:2 Landscape)",
                "832 × 1216   (2:3 Portrait)",
                "1152 × 896   (9:7 Landscape)",
                "896 × 1152   (7:9 Portrait)",
                "1536 × 640   (21:9 Ultra-wide)",
                "Custom…",
            ],
        };
    }
}
