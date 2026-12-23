using System;
using System.Linq;
using S1API.Entities;
using S1API.Entities.Appearances.AccessoryFields;
using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using S1API.Entities.Appearances.FaceLayerFields;
using S1API.Messaging;
using UnityEngine;
using VipOrders.Core;

namespace VipOrders;

/// <summary>Someone who texts orders and waits at the meetup. The host's game controls them.</summary>
public abstract class VipContact : NPC
{
    private const string Talk = "vip_orders_talk", AcceptLabel = "VIP_ACCEPT", PassLabel = "VIP_PASS";

    internal static event Action<VipContact>? HandoverChosen, Accepted, Passed;

    protected abstract string VoiceId { get; }
    protected abstract (float Gender, float Height, float Weight, string Hair, Color HairColor, Color32 Skin, string Top, Color TopColor) Look { get; }

    internal Voice Voice => Voices.Get(VoiceId);

    /// <summary>Where they stand when there's no meetup, side by side.</summary>
    internal Vector3 Home => new(-50f + 1.5f * (Voices.Regulars.ToList().FindIndex(v => v.Id == VoiceId) + 1), 1.06f, 70f);

    public override bool IsPhysical => true;

    internal static VipContact? Find(string id) => All.OfType<VipContact>().LastOrDefault(c => c.VoiceId == id && c.gameObject != null);

    protected override void ConfigurePrefab(NPCPrefabBuilder builder)
    {
        var name = Voice.Name.Split(' ');
        var look = Look;
        builder.WithIdentity(VoiceId, name[0], name.Length > 1 ? name[1] : "")
            .WithSpawnPosition(Home)
            .WithAppearanceDefaults(a =>
            {
                a.Gender = look.Gender;
                a.Height = look.Height;
                a.Weight = look.Weight;
                a.HairPath = look.Hair;
                a.HairColor = look.HairColor;
                a.SkinColor = look.Skin;
                a.LeftEyeLidColor = look.Skin;
                a.RightEyeLidColor = look.Skin;
                a.WithFaceLayer(Face.Neutral, Color.black);
                a.WithBodyLayer(look.Top, look.TopColor);
                a.WithBodyLayer(Pants.Jeans, new Color(0.2f, 0.25f, 0.35f));
                a.WithAccessoryLayer(Feet.Sneakers, Color.white);
            });
    }

    protected override void OnCreated()
    {
        base.OnCreated();
        Appearance.Build();
        Dialogue.BuildAndRegisterContainer(Talk, c => c
            .AddNode("ENTRY", "You got what I asked for?", choices => choices
                .Add("VIP_HAND_OVER", "Here's your order.")
                .Add("VIP_LEAVE", "Not yet.")));
        Dialogue.OnChoiceSelected("VIP_HAND_OVER", () => HandoverChosen?.Invoke(this));
        Dialogue.UseContainerOnInteract(Talk);
    }

    // Reply buttons come back from the save without knowing what they do.
    protected override void OnResponseLoaded(Response response)
    {
        if (response.Label == AcceptLabel) response.OnTriggered = () => Accepted?.Invoke(this);
        if (response.Label == PassLabel) response.OnTriggered = () => Passed?.Invoke(this);
    }

    // The game sends the buttons to the other player's phone without what they do.
    internal void ConnectReplies()
    {
        var replies = gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>()?.MSGConversation?.currentResponses;
        if (replies == null) return;
        foreach (var reply in replies)
        {
            if (reply == null || reply.callback != null) continue;
            if (reply.label == AcceptLabel) reply.callback = (Action)(() => Accepted?.Invoke(this));
            if (reply.label == PassLabel) reply.callback = (Action)(() => Passed?.Invoke(this));
        }
    }

    internal void Say(string text) => MelonLoader.MelonCoroutines.Start(SayOnceFree(text));

    // Spoken lines can't be read behind the conversation box, so wait for it to close.
    private System.Collections.IEnumerator SayOnceFree(string text)
    {
        for (float waited = 0; waited < 3f; waited += Time.unscaledDeltaTime)
        {
            yield return null;
            if (gameObject == null) yield break;
            if (waited > 0.25f && !Dialogue.IsDialogueInProgress) break;
        }
        Dialogue.ShowWorldText(text, 8f);
    }

    internal void TextOffer(string text) => SendTextMessage(text, new[]
    {
        new Response { Label = AcceptLabel, Text = "I'm in", OnTriggered = () => Accepted?.Invoke(this) },
        new Response { Label = PassLabel, Text = "Pass", OnTriggered = () => Passed?.Invoke(this) }
    });
}

public sealed class VipClient : VipContact
{
    protected override string VoiceId => "vip_orders_client";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0.2f, 1.02f, 0.4f, HairStyle.Spiky, Color.black, new Color32(150, 120, 95, 255), Shirts.TShirt, new Color(0.25f, 0.25f, 0.28f));
}

public sealed class VipMarlow : VipContact
{
    protected override string VoiceId => "vip_marlow";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0.1f, 1.05f, 0.2f, HairStyle.LongCurly, new Color(0.35f, 0.2f, 0.1f), new Color32(225, 185, 155, 255), Shirts.FlannelButtonUp, new Color(0.3f, 0.45f, 0.3f));
}

public sealed class VipDez : VipContact
{
    protected override string VoiceId => "vip_dez";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0f, 1f, 0.35f, HairStyle.CloseBuzzCut, Color.black, new Color32(105, 72, 52, 255), Shirts.VNeck, new Color(0.75f, 0.15f, 0.15f));
}

public sealed class VipPriya : VipContact
{
    protected override string VoiceId => "vip_priya";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (1f, 0.95f, 0.3f, HairStyle.LowBun, new Color(0.08f, 0.05f, 0.05f), new Color32(165, 118, 85, 255), Shirts.Buttonup, new Color(0.55f, 0.4f, 0.7f));
}

public sealed class VipOtis : VipContact
{
    protected override string VoiceId => "vip_otis";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0f, 0.98f, 0.85f, HairStyle.Balding, new Color(0.6f, 0.6f, 0.6f), new Color32(215, 165, 140, 255), Shirts.RolledButtonUp, new Color(0.9f, 0.7f, 0.25f));
}

public sealed class VipJune : VipContact
{
    protected override string VoiceId => "vip_june";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (1f, 1.03f, 0.15f, HairStyle.SidePartBob, new Color(0.75f, 0.6f, 0.35f), new Color32(235, 200, 175, 255), Shirts.TuckedTShirt, new Color(0.1f, 0.1f, 0.12f));
}
