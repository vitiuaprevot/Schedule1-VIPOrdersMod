using Il2CppTMPro;
using UnityEngine;

namespace VipOrders;

/// <summary>The gang's stash on the ground, with how far along it is above it. Each player's game makes its own.</summary>
internal static class StashBag
{
    private static GameObject? _root;
    private static TextMeshPro? _words;
    private static string _at = "";

    /// <summary>Call often.</summary>
    /// <param name="spot">Where it is, or empty.</param>
    /// <param name="text">Above it, or empty.</param>
    public static void Set(string spot, string text)
    {
        if (spot != _at)
        {
            Clear();
            if (spot != "" && GameFacts.Spot(spot)?.CustomerStandPoint is { } stand) Build(stand);
            _at = spot;
        }
        if (_words != null && _words.text != text) _words.text = text;
    }

    /// <summary>Every frame: the words face the player.</summary>
    public static void Animate()
    {
        if (_words == null || Camera.main is not { } eye) return;
        _words.transform.rotation = Quaternion.LookRotation(_words.transform.position - eye.transform.position);
    }

    private static void Build(Transform stand)
    {
        _root = new GameObject("VipOrders.Stash");
        _root.transform.SetPositionAndRotation(stand.position, stand.rotation);
        var wood = new Color(0.33f, 0.24f, 0.15f);
        Part(PrimitiveType.Cube, new(0, 0.28f, 0), new(1f, 0.56f, 0.62f), wood, true);
        foreach (float x in new[] { -0.42f, 0f, 0.42f }) Part(PrimitiveType.Cube, new(x, 0.29f, 0), new(0.09f, 0.6f, 0.66f), wood * 0.7f);
        for (int i = 0; i < 6; i++) Part(PrimitiveType.Cube, new(-0.3f + 0.3f * (i % 3), 0.62f, i < 3 ? -0.14f : 0.14f), new(0.25f, 0.13f, 0.22f), i % 2 == 0 ? new(0.2f, 0.42f, 0.2f) : new(0.75f, 0.72f, 0.65f));
        var words = new GameObject("Words");
        words.transform.SetParent(_root.transform, false);
        words.transform.localPosition = new Vector3(0, 1.05f, 0);
        _words = words.AddComponent<TextMeshPro>();
        _words.fontSize = 2.6f;
        _words.fontStyle = FontStyles.Bold;
        _words.alignment = TextAlignmentOptions.Center;
        _words.rectTransform.sizeDelta = new Vector2(4f, 1f);
        _words.text = "";
    }

    private static void Part(PrimitiveType kind, Vector3 at, Vector3 size, Color color, bool solid = false)
    {
        var part = GameObject.CreatePrimitive(kind);
        part.transform.SetParent(_root!.transform, false);
        part.transform.localPosition = at;
        part.transform.localScale = size;
        if (!solid) Object.Destroy(part.GetComponent<Collider>());
        var paint = part.GetComponent<MeshRenderer>();
        paint.material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(color.r, color.g, color.b, 1f) };
        paint.material.SetFloat("_Smoothness", 0.1f);
    }

    public static void Clear()
    {
        if (_root != null) Object.Destroy(_root);
        _root = null;
        _words = null;
        _at = "";
    }
}
