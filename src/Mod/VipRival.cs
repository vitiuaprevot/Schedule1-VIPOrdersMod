using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Entities.Appearances.FaceLayerFields;
using UnityEngine;
using UnityEngine.AI;
using VipOrders.Core;
using GameNpc = Il2CppScheduleOne.NPCs.NPC;

namespace VipOrders;

/// <summary>Another dealer, who sells to the crew's regulars. The host's game moves him.</summary>
public sealed class VipRival : NPC
{
    /// <summary>Only for the moment after loading, before he's indoors.</summary>
    private static readonly Vector3 Home = new(-61.5f, 1.06f, 70f);
    private const string Selling = "vip_rival_selling", Idle = "vip_rival_idle";

    /// <summary>A player told him to leave.</summary>
    internal static event Action? Threatened;

    public override bool IsPhysical => true;

    protected override void ConfigurePrefab(NPCPrefabBuilder builder) => builder
        .WithIdentity("vip_rival", Voices.RivalName, "")
        .WithSpawnPosition(Home)
        .WithAppearanceDefaults(a =>
        {
            a.Gender = 0f;
            a.Height = 0.97f;
            a.Weight = 0.15f;
            a.HairPath = HairStyle.Spiky;
            a.HairColor = new Color(0.9f, 0.8f, 0.35f);
            var skin = new Color32(200, 150, 120, 255);
            a.SkinColor = skin;
            a.LeftEyeLidColor = skin;
            a.RightEyeLidColor = skin;
            a.WithFaceLayer(Face.Neutral, Color.black);
            a.WithBodyLayer(Shirts.RolledButtonUp, new Color(0.55f, 0.1f, 0.65f));
            a.WithBodyLayer(Pants.Jeans, new Color(0.9f, 0.9f, 0.88f));
            a.WithAccessoryLayer(Feet.Sneakers, new Color(0.9f, 0.7f, 0.1f));
        });

    private bool _selling;

    protected override void OnCreated()
    {
        base.OnCreated();
        Appearance.Build();
        Dialogue.BuildAndRegisterContainer(Selling, c => c.AddNode("ENTRY", "Best stuff in town. You buying, or just looking?", choices => choices
            .Add("VIP_THREATEN", "This is our turf. Get lost.")
            .Add("VIP_LEAVE", "Just looking.")));
        Dialogue.OnChoiceSelected("VIP_THREATEN", () => Threatened?.Invoke());
        Dialogue.BuildAndRegisterContainer(Idle, c => c.AddNode("ENTRY", "I'm not here. You never saw me.", choices => choices.Add("VIP_LEAVE", "Sure.")));
        Dialogue.UseContainerOnInteract(Idle);
        _selling = false;
    }

    internal static VipRival? Me => All.OfType<VipRival>().LastOrDefault(r => r.gameObject != null);
    internal static GameNpc? Body => Me is { } me ? me.gameObject.GetComponent<GameNpc>() : null;

    /// <summary>What he says when a player talks to him, on this player's game.</summary>
    internal static void SetTalk(bool selling)
    {
        if (Me is not { } me || me._selling == selling || me.Dialogue.IsDialogueInProgress) return;
        if (me.Dialogue.UseContainerOnInteract(selling ? Selling : Idle)) me._selling = selling;
    }

    internal static void Say(string text, float seconds = 4f) => Me?.Dialogue.ShowWorldText(text, seconds);

    /// <summary>Somewhere to run: away from everyone, and not past anyone.</summary>
    internal static void Run(GameNpc body, IReadOnlyCollection<Vector3> players, System.Random rng)
    {
        var here = body.transform.position;
        Vector3? best = null;
        float most = float.MinValue;
        int turn = rng.Next(30);
        for (int i = 0; i < 12; i++)
        {
            var way = Quaternion.Euler(0, turn + i * 30, 0) * Vector3.forward;
            if (!NavMesh.SamplePosition(here + way * 22f, out var hit, 4f, NavMesh.AllAreas) || !body.Movement.CanGetTo(hit.position, 1.5f)) continue;
            float score = 0;
            foreach (var p in players)
            {
                float near = Mathf.Max(3f, Vector3.Distance(p, here));
                score -= 20f / near * Vector3.Dot(way, (p - here).normalized);
                score += Mathf.Min(40f, Vector3.Distance(p, hit.position)) / 20f;
            }
            if (score <= most) continue;
            (most, best) = (score, hit.position);
        }
        if (best is { } go) body.Movement.SetDestination(go);
    }
}
