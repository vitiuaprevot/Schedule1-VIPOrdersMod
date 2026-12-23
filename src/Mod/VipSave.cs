using System;
using System.Text.Json;
using MelonLoader;
using S1API.Internal.Abstraction;
using S1API.Saveables;
using VipOrders.Core;

namespace VipOrders;

/// <summary>
/// Keeps the order and level with the host's save. S1API makes one of these and reuses it for every save,
/// so <see cref="Data"/> has to be cleared on the way back to the menu.
/// </summary>
public sealed class VipSave : Saveable
{
    private static VipSave? _instance;
    private static string? _latest;

    // Kept as text and read here, so a damaged file can't stop other mods' saves from loading.
    [SaveableField("vip_orders")] private string? _json;

    public VipSave()
    {
        _instance = this;
        _json = _latest;
    }

    internal static SaveData? Data
    {
        get
        {
            if (string.IsNullOrEmpty(_latest)) return null;
            try { return JsonSerializer.Deserialize<SaveData>(_latest); }
            catch (JsonException e)
            {
                MelonLogger.Warning($"The saved VIP orders can't be read, so they start fresh. {e.Message}");
                return null;
            }
        }
        set
        {
            _latest = value == null ? null : JsonSerializer.Serialize(value);
            if (_instance != null) _instance._json = _latest;
        }
    }

    protected override void OnLoaded() => _latest = _json;
}
