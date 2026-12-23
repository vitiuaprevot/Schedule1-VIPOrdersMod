using S1API.Entities.Appearances.BodyLayerFields;
using S1API.Entities.Appearances.CustomizationFields;
using UnityEngine;

namespace VipOrders;

/// <summary>People who only turn up at parties. If the party gets good, some of them want to buy too.</summary>
public abstract class VipGoer : VipContact { }

public sealed class VipKiki : VipGoer
{
    protected override string VoiceId => "vip_party_1";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (1f, 0.96f, 0.2f, HairStyle.LongCurly, new Color(0.85f, 0.25f, 0.5f), new Color32(240, 205, 180, 255), Shirts.VNeck, new Color(0.95f, 0.8f, 0.2f));
}

public sealed class VipBruno : VipGoer
{
    protected override string VoiceId => "vip_party_2";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0f, 1.07f, 0.9f, HairStyle.CloseBuzzCut, new Color(0.1f, 0.08f, 0.06f), new Color32(190, 140, 110, 255), Shirts.RolledButtonUp, new Color(0.85f, 0.2f, 0.2f));
}

public sealed class VipTasha : VipGoer
{
    protected override string VoiceId => "vip_party_3";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (1f, 1f, 0.35f, HairStyle.LowBun, new Color(0.12f, 0.08f, 0.07f), new Color32(120, 82, 60, 255), Shirts.TuckedTShirt, new Color(0.2f, 0.75f, 0.7f));
}

public sealed class VipLeon : VipGoer
{
    protected override string VoiceId => "vip_party_4";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0f, 1.04f, 0.1f, HairStyle.Spiky, new Color(0.3f, 0.65f, 0.35f), new Color32(230, 190, 165, 255), Shirts.TShirt, new Color(0.15f, 0.15f, 0.2f));
}

public sealed class VipFran : VipGoer
{
    protected override string VoiceId => "vip_party_5";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (1f, 0.94f, 0.7f, HairStyle.SidePartBob, new Color(0.7f, 0.7f, 0.72f), new Color32(225, 180, 155, 255), Shirts.Buttonup, new Color(0.9f, 0.45f, 0.7f));
}

public sealed class VipMoose : VipGoer
{
    protected override string VoiceId => "vip_party_6";
    protected override (float, float, float, string, Color, Color32, string, Color) Look =>
        (0f, 1.1f, 1f, HairStyle.Balding, new Color(0.45f, 0.28f, 0.12f), new Color32(220, 175, 150, 255), Shirts.FlannelButtonUp, new Color(0.25f, 0.35f, 0.75f));
}
