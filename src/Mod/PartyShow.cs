using System;
using Il2CppScheduleOne;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.ObjectScripts;
using MelonLoader;
using UnityEngine;
using VipOrders.Core;
using Object = UnityEngine.Object;

namespace VipOrders;

/// <summary>The jukebox and the coloured lights. Each player's game makes its own.</summary>
internal static class PartyShow
{
    private const float HeardFrom = 75f;
    private static readonly Color[] Colours = { new(1f, 0.15f, 0.5f), new(0.15f, 0.5f, 1f), new(0.3f, 1f, 0.35f), new(1f, 0.6f, 0.1f) };

    private static GameObject? _root;
    private static AudioSource? _music;
    private static Light[] _lights = Array.Empty<Light>();
    private static string _at = "";
    private static float _volume;
    private static double _hype;
    private static bool _failed;

    public static bool Playing => _music != null && _music.isPlaying;

    /// <summary>Call often.</summary>
    /// <param name="spot">Where it should be on, or empty.</param>
    public static void Set(string spot, double hype)
    {
        _hype = hype;
        if (spot == _at) return;
        Clear();
        _at = spot;
        if (spot == "" || PartyFloor.At(spot) is not { } floor) return;
        try { Build(floor, spot); }
        catch (Exception e)
        {
            if (!_failed) MelonLogger.Warning($"The party has no music or lights: {e.Message}");
            _failed = true;
        }
    }

    private static void Build(PartyFloor floor, string spot)
    {
        _root = new GameObject("VipOrders.Party");
        _root.transform.position = floor.Speaker;
        _root.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(floor.Middle - floor.Speaker, Vector3.up));

        _lights = new Light[Colours.Length];
        for (int i = 0; i < _lights.Length; i++)
        {
            var holder = new GameObject("Light");
            holder.transform.SetParent(_root.transform, false);
            holder.transform.position = floor.Middle + Quaternion.Euler(0, 90 * i + 45, 0) * Vector3.forward * 3f + Vector3.up * 2.6f;
            var light = _lights[i] = holder.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = Colours[i];
            light.range = 9f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
        }

        var jukebox = Registry.GetItem("jukebox")?.TryCast<BuildableItemDefinition>()?.BuiltItem?.TryCast<Jukebox>();
        if (jukebox == null) { MelonLogger.Warning("The game has no jukebox, so the party has no music."); return; }
        CopyLook(jukebox.transform, _root.transform);
        int day = 0;
        foreach (char c in spot) day = (day * 31 + c) & 0xffff;
        var tracks = jukebox.TrackList;
        var clip = tracks[(day + GameFacts.Now / OrderBook.Day) % tracks.Length].Clip;
        clip.LoadAudioData();
        var like = jukebox.GetComponentInChildren<AudioSource>(true);
        _music = _root.AddComponent<AudioSource>();
        _music.clip = clip;
        _music.loop = true;
        _music.outputAudioMixerGroup = like == null ? null : like.outputAudioMixerGroup;
        _music.spatialBlend = 1f;
        _music.dopplerLevel = 0f;
        _music.rolloffMode = AudioRolloffMode.Linear;
        _music.minDistance = 5f;
        _music.maxDistance = HeardFrom;
        _music.volume = _volume = 0f;
        _music.Play();
    }

    /// <summary>Only what it looks like. The real thing would be a jukebox someone could pick up.</summary>
    private static void CopyLook(Transform from, Transform to)
    {
        foreach (var renderer in from.GetComponentsInChildren<MeshRenderer>(false))
        {
            var mesh = renderer.GetComponent<MeshFilter>();
            if (Building(renderer.transform, from) || mesh == null || mesh.sharedMesh == null || !renderer.enabled || LowDetail(renderer.transform)) continue;
            var part = new GameObject(renderer.name);
            part.transform.SetParent(to, false);
            part.transform.localPosition = from.InverseTransformPoint(renderer.transform.position);
            part.transform.localRotation = Quaternion.Inverse(from.rotation) * renderer.transform.rotation;
            part.transform.localScale = renderer.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        }
        var solid = to.gameObject.AddComponent<BoxCollider>();
        solid.center = new Vector3(0, 0.8f, 0);
        solid.size = new Vector3(0.8f, 1.6f, 0.6f);
    }

    /// <summary>Whether it's only there to help the player put it down.</summary>
    private static bool Building(Transform part, Transform root)
    {
        for (var at = part; at != null && at != root; at = at.parent)
            if (at.name is "BuildPoint" or "Bounds" or "FootprintTiles" or "Arrow" or "Collider" or "IntObj") return true;
        return false;
    }

    private static bool LowDetail(Transform part) => part.name.Contains("LOD") && !part.name.Contains("LOD0") && !part.name.Contains("LOD 0");

    /// <summary>Every frame, while it's on.</summary>
    public static void Animate()
    {
        if (_root == null) return;
        float want = Hype.Volume(_hype);
        if (_music != null) _music.volume = _volume = Mathf.MoveTowards(_volume, want, Time.deltaTime * 0.25f);
        float speed = 0.5f + (float)_hype / 40f;
        for (int i = 0; i < _lights.Length; i++)
        {
            if (_lights[i] == null) continue;
            float beat = Mathf.Sin(Time.time * speed * Mathf.PI + i * Mathf.PI / 2f);
            _lights[i].intensity = want * (2.2f + 1.6f * beat);
            _lights[i].color = Color.Lerp(Colours[i], Colours[(i + 1) % Colours.Length], Mathf.PingPong(Time.time * speed * 0.4f, 1f));
        }
    }

    /// <summary>It cuts out at once.</summary>
    public static void Clear()
    {
        if (_root != null) Object.Destroy(_root);
        _root = null;
        _music = null;
        _lights = Array.Empty<Light>();
        _at = "";
    }
}
