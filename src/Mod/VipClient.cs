using System;
using MelonLoader;
using S1API.Entities;
using S1API.Messaging;
using UnityEngine;

namespace VipOrders;

/// <summary>The client who texts orders and waits at the meetup.</summary>
public sealed class VipClient : NPC
{
    private const string Talk = "vip_orders_talk";

    internal static readonly Vector3 Home = new(-50f, 1.06f, 70f);

    internal static event Action? HandoverChosen;

    public override bool IsPhysical => true;

    protected override void ConfigurePrefab(NPCPrefabBuilder builder) =>
        builder.WithIdentity("vip_orders_client", "Unknown", "Number")
            .WithSpawnPosition(Home)
            .WithAppearanceDefaults(a =>
            {
                a.Gender = 0.2f;
                a.Height = 1.02f;
                a.Weight = 0.4f;
                a.HairPath = "Avatar/Hair/Spiky/Spiky";
            });

    protected override void OnCreated()
    {
        base.OnCreated();
        Appearance.Build();
        Dialogue.BuildAndRegisterContainer(Talk, c => c
            .AddNode("ENTRY", "You got what I asked for?", choices => choices
                .Add("VIP_HAND_OVER", "Here's your order.", "VIP_CHECK")
                .Add("VIP_LEAVE", "Not yet."))
            .AddNode("VIP_CHECK", "Let me take a look..."));
        Dialogue.OnChoiceSelected("VIP_HAND_OVER", () => HandoverChosen?.Invoke());
        Dialogue.UseContainerOnInteract(Talk);
        MelonLogger.Msg($"The client is in the world at {Position}.");
    }

    internal void Say(string text) => Dialogue.ShowWorldText(text, 5f);

    internal void TextOffer(int amount, int pay, Action accept, Action pass) => SendTextMessage(
        $"Need {amount} units, packaged. Any product. ${pay:N0} cash, in person. You in?",
        new[]
        {
            new Response { Label = "VIP_ACCEPT", Text = "I'm in", OnTriggered = accept },
            new Response { Label = "VIP_PASS", Text = "Pass", OnTriggered = pass }
        });
}
