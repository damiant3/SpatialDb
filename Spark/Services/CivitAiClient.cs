using System.Net.Http;
using System.Text.Json.Nodes;
using Common.Core.Net;
///////////////////////////////////////////////
namespace Spark.Services;

/// <summary>
/// Client for the CivitAI REST API. Inherits <see cref="HttpServiceClient"/>
/// for socket-level pre-checks so calls never throw on unreachable/404 responses.
/// </summary>
sealed class CivitAiClient : HttpServiceClient
{
    public CivitAiClient(ServiceUri<CivitAiApi> endpoint)
        : base(endpoint.Value, TimeSpan.FromSeconds(30)) { }

    /// <summary>
    /// Look up a model version by file hash and return its trained trigger words.
    /// Returns empty string if unreachable, not found, or the model has none.
    /// Never throws.
    /// </summary>
    public async Task<string> GetTriggerWordsByHashAsync(string hash)
    {
        if (hash.Length == 0) return "";
        if (!await IsReachableAsync()) return "";
        try
        {
            using HttpResponseMessage resp = await GetAsync($"api/v1/model-versions/by-hash/{hash}");
            if (!resp.IsSuccessStatusCode) return "";
            string json = await resp.Content.ReadAsStringAsync();
            JsonArray? trainedWords = JsonNode.Parse(json)?["trainedWords"]?.AsArray();
            if (trainedWords is null || trainedWords.Count == 0) return "";
            return string.Join(", ", trainedWords
                .Select(w => w?.GetValue<string>() ?? "")
                .Where(w => w.Length > 0));
        }
        catch { return ""; }
    }

    /// <summary>
    /// Search for LoRA models. Returns parsed results ready for display.
    /// Returns empty list if unreachable or the API fails. Never throws.
    /// </summary>
    public async Task<List<LoraSearchResult>> SearchLorasAsync(string query, bool sortByDownloads = false)
    {
        if (!await IsReachableAsync()) return [];
        try
        {
            string sort = sortByDownloads ? "Most Downloaded" : "Highest Rated";
            string path = $"api/v1/models?types=LORA&sort={Uri.EscapeDataString(sort)}&limit=30&nsfw=false";
            if (!string.IsNullOrWhiteSpace(query))
                path += $"&query={Uri.EscapeDataString(query)}";

            using HttpResponseMessage resp = await GetAsync(path);
            if (!resp.IsSuccessStatusCode) return [];
            string json = await resp.Content.ReadAsStringAsync();
            JsonArray? items = JsonNode.Parse(json)?["items"]?.AsArray();
            if (items is null || items.Count == 0) return [];

            List<LoraSearchResult> results = [];
            foreach (JsonNode? item in items)
            {
                if (item is null) continue;
                LoraSearchResult? result = ParseSearchResult(item);
                if (result is not null) results.Add(result);
            }

            results.Sort((a, b) =>
            {
                int cmp = b.IsSdxlCompatible.CompareTo(a.IsSdxlCompatible);
                return cmp != 0 ? cmp : b.Downloads.CompareTo(a.Downloads);
            });
            return results;
        }
        catch { return []; }
    }

    static LoraSearchResult? ParseSearchResult(JsonNode item)
    {
        int modelId = item["id"]?.GetValue<int>() ?? 0;
        string name = item["name"]?.GetValue<string>() ?? "";

        int downloads = item["stats"]?["downloadCount"]?.GetValue<int>() ?? 0;
        double rating = item["stats"]?["rating"]?.GetValue<double>() ?? 0;

        JsonArray? tagsArr = item["tags"]?.AsArray();
        string tags = tagsArr is not null
            ? string.Join(", ", tagsArr.Select(t => t?.GetValue<string>() ?? "").Where(t => t.Length > 0).Take(5))
            : "";

        JsonArray? versions = item["modelVersions"]?.AsArray();
        if (versions is null || versions.Count == 0) return null;

        // Prefer SDXL versions
        JsonNode? bestVersion = null;
        foreach (JsonNode? v in versions)
        {
            string? baseModel = v?["baseModel"]?.GetValue<string>();
            if (baseModel?.Contains("SDXL", StringComparison.OrdinalIgnoreCase) == true)
            {
                bestVersion = v;
                break;
            }
        }
        bestVersion ??= versions[0];

        string baseModelStr = bestVersion?["baseModel"]?.GetValue<string>() ?? "Unknown";
        int versionId = bestVersion?["id"]?.GetValue<int>() ?? 0;

        JsonArray? trainedWords = bestVersion?["trainedWords"]?.AsArray();
        string triggerWords = trainedWords is not null
            ? string.Join(", ", trainedWords.Select(w => w?.GetValue<string>() ?? "").Where(w => w.Length > 0))
            : "";

        string thumbnailUrl = "";
        JsonArray? images = bestVersion?["images"]?.AsArray();
        if (images is { Count: > 0 })
            thumbnailUrl = images[0]?["url"]?.GetValue<string>() ?? "";

        string downloadUrl = "";
        string fileName = "";
        JsonArray? files = bestVersion?["files"]?.AsArray();
        if (files is not null)
        {
            foreach (JsonNode? f in files)
            {
                string? fName = f?["name"]?.GetValue<string>();
                if (fName?.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) == true)
                {
                    downloadUrl = f?["downloadUrl"]?.GetValue<string>() ?? "";
                    fileName = fName;
                    break;
                }
            }
            if (downloadUrl.Length == 0 && files.Count > 0)
            {
                downloadUrl = files[0]?["downloadUrl"]?.GetValue<string>() ?? "";
                fileName = files[0]?["name"]?.GetValue<string>() ?? "";
            }
        }

        bool isSdxl = baseModelStr.Contains("SDXL", StringComparison.OrdinalIgnoreCase);
        string modelPageUrl = modelId > 0
            ? $"https://civitai.com/models/{modelId}?modelVersionId={versionId}"
            : "";

        return new LoraSearchResult
        {
            Name = name,
            BaseModel = baseModelStr,
            Downloads = downloads,
            Rating = Math.Round(rating, 1),
            Tags = tags,
            TriggerWords = triggerWords,
            ThumbnailUrl = thumbnailUrl,
            DownloadUrl = downloadUrl,
            FileName = fileName,
            IsSdxlCompatible = isSdxl,
            ModelPageUrl = modelPageUrl,
        };
    }
}

sealed class LoraSearchResult
{
    public string Name { get; init; } = "";
    public string BaseModel { get; init; } = "";
    public int Downloads { get; init; }
    public double Rating { get; init; }
    public string Tags { get; init; } = "";
    public string TriggerWords { get; init; } = "";
    public string ThumbnailUrl { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public string FileName { get; init; } = "";
    public bool IsSdxlCompatible { get; init; }
    public string ModelPageUrl { get; init; } = "";
    public bool HasTriggerWords => TriggerWords.Length > 0;
}
