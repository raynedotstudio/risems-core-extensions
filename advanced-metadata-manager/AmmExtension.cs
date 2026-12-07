using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Rise.Extensibility;

[assembly: RiseExtension(typeof(Rise.Amm.AmmExtension))]

namespace Rise.Amm;

// Named requests the player can make. Payloads and results are the JSON DTOs in MediaTagModels.cs.
public sealed class AmmExtension : IRiseExtension
{
    private PropertiesWindow? propertiesWindow;
    private ConvertWindow? convertWindow;
    private AmmHostServices? hostServices;
    private DispatcherQueue? uiQueue;

    public void Initialize(IExtensionHost host)
    {
        // Windows must be created on the UI thread. The player calls Handle from its UI thread, so capture it here.
        uiQueue = DispatcherQueue.GetForCurrentThread();
        hostServices = new AmmHostServices(host);

        host.Handle("amm.showProperties", payload => OnUi(() =>
        {
            var request = Deserialize<ShowPropertiesRequest>(payload);
            ShowProperties(request.Data, request.LyricsAvailable, host);
        }));

        host.Handle("amm.showConvert", payload => OnUi(() =>
        {
            var request = Deserialize<ShowConvertRequest>(payload);
            ShowConvert(request.SourcePath, request.IsVideo);
        }));

        // Describes the Properties menu item and its keyboard shortcut. The host builds both from this.
        host.Handle("amm.menu", _ =>
            Task.FromResult<JsonElement?>(Serialize(new
            {
                glyph = "\uF0E3",
                key = "I",
                ctrl = true,
                shift = false,
            })));

        host.Handle("amm.read", payload =>
        {
            var request = Deserialize<ReadRequest>(payload);
            var data = MediaTagService.Read(request.Input, request.DefaultAppName);
            return Task.FromResult<JsonElement?>(Serialize(data));
        });

        host.Handle("amm.save", async payload =>
        {
            var update = Deserialize<MediaTagUpdate>(payload);
            await MediaTagService.SaveAsync(update);
            return null;
        });

        host.Handle("amm.copyMetadata", payload =>
        {
            var request = Deserialize<CopyMetadataRequest>(payload);
            MediaTagService.CopyMetadata(request.SourcePath, request.DestinationPath);
            return Task.FromResult<JsonElement?>(null);
        });
    }

    private void ShowProperties(MediaTagData data, bool lyricsAvailable, IExtensionHost host)
    {
        propertiesWindow?.Close();
        propertiesWindow = new PropertiesWindow(data, hostServices!, update => SaveFromWindow(update, host), lyricsAvailable);
        propertiesWindow.Closed += (_, _) => propertiesWindow = null;
        propertiesWindow.Activate();
    }

    private void ShowConvert(string sourcePath, bool isVideo)
    {
        if (convertWindow != null)
        {
            convertWindow.Activate();
            return;
        }
        convertWindow = new ConvertWindow(sourcePath, isVideo, hostServices!);
        convertWindow.Closed += (_, _) => convertWindow = null;
        convertWindow.Activate();
    }

    // Save runs in the player, which owns the playback stop and reopen around the write. The window gets the result.
    private static async Task<(bool Success, string? Error)> SaveFromWindow(MediaTagUpdate update, IExtensionHost host)
    {
        var response = await host.Request("host.saveMediaTags", Serialize(update));
        if (response is not { ValueKind: JsonValueKind.Object } r) return (false, "The player did not respond.");
        var success = r.TryGetProperty("success", out var s) && s.GetBoolean();
        var error = r.TryGetProperty("error", out var e) ? e.GetString() : null;
        return (success, error);
    }

    private Task<JsonElement?> OnUi(Action action)
    {
        var tcs = new TaskCompletionSource<JsonElement?>();
        var queue = uiQueue;
        if (queue == null || queue.HasThreadAccess)
        {
            RunUi(action, tcs);
            return tcs.Task;
        }
        queue.TryEnqueue(() => RunUi(action, tcs));
        return tcs.Task;
    }

    private static void RunUi(Action action, TaskCompletionSource<JsonElement?> tcs)
    {
        try
        {
            action();
            tcs.SetResult(null);
        }
        catch (Exception ex)
        {
            tcs.SetException(ex);
        }
    }

    private static T Deserialize<T>(JsonElement? payload) =>
        payload is { } p
            ? p.Deserialize<T>(AmmJson.Options) ?? throw new ArgumentException($"Missing payload for {typeof(T).Name}.")
            : throw new ArgumentException($"Missing payload for {typeof(T).Name}.");

    private static JsonElement? Serialize<T>(T value) => JsonSerializer.SerializeToElement(value, AmmJson.Options);
}

public sealed record ShowPropertiesRequest(MediaTagData Data, bool LyricsAvailable);

public sealed record ShowConvertRequest(string SourcePath, bool IsVideo);

public sealed record ReadRequest(MediaTagInput Input, string? DefaultAppName);

public sealed record CopyMetadataRequest(string SourcePath, string DestinationPath);
