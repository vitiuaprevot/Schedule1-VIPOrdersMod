using System.Linq;
using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Entities.Appearances.FaceLayerFields;
using UnityEngine;
using VipOrders.Core;
using GameNpc = Il2CppScheduleOne.NPCs.NPC;

namespace VipOrders;

/// <summary>Someone paid to hurt a player. The host's game controls them. There's one for each look in <see cref="Voices.HitLook"/>, because the looks are fixed when the game loads.</summary>
public abstract class VipHitman : NPC
{
    protected abstract int Number { get; }
    protected abstract void Dress(NPCPrefabBuilder.AvatarDefaultsBuilder a);

    private Vector3 Home => new(-60f - 1.5f * Number, 1.06f, 72f);

    public override bool IsPhysical => true;

    protected override void ConfigurePrefab(NPCPrefabBuilder builder) => builder
        .WithIdentity("vip_hitman_" + Number, "Quiet", "stranger")
        .WithSpawnPosition(Home)
        .WithAppearanceDefaults(a =>
        {
            a.Height = 1f;
            a.WithFaceLayer(Face.Neutral, Color.black);
            Dress(a);
            a.WithAccessoryLayer(Feet.Sneakers, new Color(0.15f, 0.15f, 0.15f));
        });

    protected static void Skin(NPCPrefabBuilder.AvatarDefaultsBuilder a, Color32 skin)
    {
        a.SkinColor = skin;
        a.LeftEyeLidColor = skin;
        a.RightEyeLidColor = skin;
    }

    protected override void OnCreated()
    {
        base.OnCreated();
        Appearance.Build();
    }

    internal static VipHitman? Find(int look) => All.OfType<VipHitman>().LastOrDefault(h => h.Number == look && h.gameObject != null);
    internal GameNpc? Body => gameObject.GetComponent<GameNpc>();

    /// <summary>Back to where they wait, once nobody can see it. True when they're there.</summary>
    internal static bool SendHome()
    {
        bool all = true;
        foreach (var h in All.OfType<VipHitman>().Where(h => h.gameObject != null))
        {
            if (Vector3.Distance(h.Position, h.Home) < 6f) continue;
            if (VipOrdersMod.AnyoneWithin(40f, h.Position)) { all = false; continue; }
            h.Movement.SpeedMultiplier = 1f;
            Hideouts.Wake(h.Body);
            h.Body?.Movement.Stop();
            h.Movement.Warp(h.Home);
        }
        return all;
    }
}

public sealed class VipHitmanCap : VipHitman
{
    protected override int Number => 0;
    protected override void Dress(NPCPrefabBuilder.AvatarDefaultsBuilder a)
    {
        a.Gender = 0f;
        a.Weight = 0.4f;
        a.HairPath = HairStyle.CloseBuzzCut;
        a.HairColor = new Color(0.15f, 0.1f, 0.08f);
        Skin(a, new Color32(205, 160, 130, 255));
        a.WithBodyLayer(Shirts.TShirt, new Color(0.1f, 0.5f, 0.15f));
        a.WithBodyLayer(Pants.Jeans, new Color(0.2f, 0.22f, 0.3f));
        a.WithAccessoryLayer(Head.Cap, new Color(0.8f, 0.05f, 0.05f));
    }
}

public sealed class VipHitmanJacket : VipHitman
{
    protected override int Number => 1;
    protected override void Dress(NPCPrefabBuilder.AvatarDefaultsBuilder a)
    {
        a.Gender = 0.1f;
        a.Weight = 0.55f;
        a.HairPath = "";
        a.HairColor = Color.grey;
        Skin(a, new Color32(225, 180, 155, 255));
        a.WithBodyLayer(Shirts.Buttonup, new Color(0.9f, 0.9f, 0.9f));
        a.WithBodyLayer(Pants.Jeans, new Color(0.15f, 0.15f, 0.17f));
        a.WithAccessoryLayer(Chest.Blazer, new Color(0.45f, 0.45f, 0.48f));
        a.WithAccessoryLayer(Head.LegendSunglasses, Color.black);
    }
}

public sealed class VipHitmanBeanie : VipHitman
{
    protected override int Number => 2;
    protected override void Dress(NPCPrefabBuilder.AvatarDefaultsBuilder a)
    {
        a.Gender = 1f;
        a.Weight = 0.25f;
        a.HairPath = HairStyle.ShoulderLength;
        a.HairColor = new Color(0.3f, 0.15f, 0.08f);
        Skin(a, new Color32(170, 120, 90, 255));
        a.WithBodyLayer(Shirts.TShirt, new Color(0.15f, 0.3f, 0.8f));
        a.WithBodyLayer(Pants.Jeans, new Color(0.12f, 0.12f, 0.14f));
        a.WithAccessoryLayer(Head.Beanie, new Color(0.95f, 0.8f, 0.1f));
    }
}
