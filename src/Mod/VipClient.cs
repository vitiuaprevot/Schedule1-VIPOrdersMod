using System;
using System.Collections.Generic;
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
    private const string Talk = "vip_orders_talk", Idle = "vip_orders_idle";

    private static readonly Dictionary<string, Word> Buttons = new()
    {
        ["VIP_ACCEPT"] = Word.Accept, ["VIP_PASS"] = Word.Pass, ["VIP_ASK"] = Word.Ask, ["VIP_CALL_OFF"] = Word.CallOff, ["VIP_MORE"] = Word.More,
        ["VIP_BAIT"] = Word.Bait, ["VIP_TURN"] = Word.Turn, ["VIP_CUT_OFF"] = Word.CutOff, ["VIP_CATER"] = Word.Cater, ["VIP_SKIP"] = Word.Skip,
        ["VIP_ROB"] = Word.Rob, ["VIP_LEAVE_IT"] = Word.LeaveIt
    };

    internal static event Action<VipContact>? HandoverChosen;
    internal static event Action<VipContact, Word>? Replied;

    protected abstract string VoiceId { get; }
    protected abstract (float Gender, float Height, float Weight, string Hair, Color HairColor, Color32 Skin, string Top, Color TopColor) Look { get; }

    internal Voice Voice => Voices.Get(VoiceId);

    /// <summary>Only for the moment after loading, before they're indoors.</summary>
    private Vector3 Home => Voices.Crowd.ToList().FindIndex(v => v.Id == VoiceId) is >= 0 and var goer
        ? new(-50f + 1.5f * goer, 1.06f, 72f) : new(-50f + 1.5f * (Voices.Regulars.ToList().FindIndex(v => v.Id == VoiceId) + 1), 1.06f, 70f);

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
        Dialogue.BuildAndRegisterContainer(Idle, c => c.AddNode("ENTRY", "I'm not waiting on anything.", choices => choices.Add("VIP_LEAVE", "Never mind.")));
        Dialogue.UseContainerOnInteract(Idle);
        _waiting = false;
    }

    private bool _waiting;

    /// <summary>Whether they ask for an order when a player talks to them.</summary>
    internal void SetTalk(bool waiting)
    {
        if (_waiting == waiting || Dialogue.IsDialogueInProgress) return;
        if (Dialogue.UseContainerOnInteract(waiting ? Talk : Idle)) _waiting = waiting;
    }

    /// <param name="fate">For a caught rat. Otherwise it's for setting up a fake meetup.</param>
    internal void ShowRatButtons(bool fate)
    {
        var replies = fate ? new[] { Button(Word.Turn, "You work for me now"), Button(Word.CutOff, "We're done") } : new[] { Button(Word.Bait, "Got something big. Meet me?") };
        if (!Show(replies)) Text("Hey, it's " + Voice.Name + ".", () => true, replies);
    }

    // Reply buttons come back from the save without knowing what they do.
    protected override void OnResponseLoaded(Response response)
    {
        if (Buttons.TryGetValue(response.Label ?? "", out var word)) response.OnTriggered = () => Replied?.Invoke(this, word);
    }

    private Il2CppScheduleOne.Messaging.MSGConversation? Conversation =>
        gameObject == null ? null : gameObject.GetComponent<Il2CppScheduleOne.NPCs.NPC>()?.MSGConversation;

    // The game sends the buttons to the other player's phone without what they do.
    internal void ConnectReplies()
    {
        var replies = Conversation?.currentResponses;
        if (replies == null) return;
        foreach (var reply in replies)
            if (reply != null && reply.OnResponseChosen == null && Buttons.TryGetValue(reply.Label ?? "", out var word))
                reply.OnResponseChosen = (Action)(() => Replied?.Invoke(this, word));
    }

    internal void Say(string text, float seconds = 8f) => MelonLoader.MelonCoroutines.Start(SayOnceFree(text, seconds));

    // Spoken lines can't be read behind the conversation box, so wait for it to close.
    private System.Collections.IEnumerator SayOnceFree(string text, float seconds)
    {
        for (float waited = 0; waited < 3f; waited += Time.unscaledDeltaTime)
        {
            yield return null;
            if (gameObject == null) yield break;
            if (waited > 0.25f && !Dialogue.IsDialogueInProgress) break;
        }
        Dialogue.ShowWorldText(text, seconds);
    }

    /// <param name="question">The one question, or null once it's been asked.</param>
    /// <param name="still">Checked just before sending, because the other player may have answered in between.</param>
    /// <param name="more">Whether the crew can still ask for more money.</param>
    internal void TextOffer(string text, string? question, bool more, Func<bool> still) => Text(text, still, ForOffer(question, more));

    internal void TextInvite(string text, Func<bool> still) => Text(text, still, ForInvite());

    /// <inheritdoc cref="ShowOfferButtons"/>
    internal bool ShowInviteButtons() => Show(ForInvite());

    private Response[] ForInvite() => new[] { Button(Word.Cater, "We'll be there"), Button(Word.Skip, "Can't make it") };

    internal void TextStash(string text, Func<bool> still) => Text(text, still, ForStash());

    /// <inheritdoc cref="ShowOfferButtons"/>
    internal bool ShowStashButtons() => Show(ForStash());

    private Response[] ForStash() => new[] { Button(Word.Rob, "We'll take it"), Button(Word.LeaveIt, "Too risky") };

    internal void TextOpen(string text, Func<bool> still) => Text(text, still, Button(Word.CallOff, "Call it off"));

    /// <summary>The game saves the buttons but doesn't bring them back. This does, without sending the text again.</summary>
    /// <returns>False if the text isn't there either.</returns>
    internal bool ShowOfferButtons(string? question, bool more) => Show(ForOffer(question, more));

    /// <inheritdoc cref="ShowOfferButtons"/>
    internal bool ShowOpenButtons() => Show(Button(Word.CallOff, "Call it off"));

    private Response[] ForOffer(string? question, bool more)
    {
        var replies = new List<Response> { Button(Word.Accept, "I'm in") };
        if (question != null) replies.Add(Button(Word.Ask, question));
        if (more) replies.Add(Button(Word.More, "Can you pay more?"));
        replies.Add(Button(Word.Pass, "Pass"));
        return replies.ToArray();
    }

    private bool Show(params Response[] replies)
    {
        if (Conversation is not { MessageHistoryCount: > 0 } conversation) return false;
        var list = new Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.Messaging.Response>();
        foreach (var reply in replies)
            list.Add(new Il2CppScheduleOne.Messaging.Response(
                new Il2CppScheduleOne.Messaging.ResolvableText(new Il2CppScheduleOne.Messaging.ResolvableArg(Il2CppScheduleOne.Messaging.EResolverType.Literal, reply.Text)), reply.Label, reply.OnTriggered));
        SentButtons = true;
        conversation.ShowResponses(list, 0f, true);
        return true;
    }

    /// <summary>For when the order's over: old buttons go away.</summary>
    internal void TextEnd(string? text)
    {
        if (Conversation is { AreResponsesActive: true } conversation) conversation.ClearResponses(true);
        if (text != null) TextOnly(text);
    }

    internal void TextOnly(string text) => Text(text, () => true);

    /// <summary>Only on this player's phone.</summary>
    /// <returns>False if the phone isn't ready for it yet.</returns>
    internal bool TextHere(string text)
    {
        if (Conversation is not { } conversation) return false;
        conversation.SendMessage(new Il2CppScheduleOne.Messaging.Message(text, Il2CppScheduleOne.Messaging.Message.ESenderType.Other, true), 0f, true, false);
        return true;
    }


    private Response Button(Word word, string text) => new()
    {
        Label = Buttons.First(b => b.Value == word).Key, Text = text, OnTriggered = () => Replied?.Invoke(this, word)
    };

    /// <summary>Whether buttons were sent, or are about to be, since the game loaded.</summary>
    internal bool SentButtons { get; private set; }

    private void Text(string text, Func<bool> still, params Response[] replies)
    {
        SentButtons |= replies.Length > 0;
        MelonLoader.MelonCoroutines.Start(TextSoon(text, still, replies));
    }

    // The game clears the buttons after a tap, which would take new ones with it if they were sent straight away.
    private System.Collections.IEnumerator TextSoon(string text, Func<bool> still, Response[] replies)
    {
        yield return new WaitForSeconds(1.5f);
        if (gameObject == null || !still()) yield break;
        if (replies.Length == 0) SendTextMessage(text);
        else SendTextMessage(text, replies);
    }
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
