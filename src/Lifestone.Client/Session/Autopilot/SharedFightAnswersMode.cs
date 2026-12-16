namespace Lifestone.Client.Session.Autopilot;

/// <summary>The <c>shared_fight_answers</c> setting of her settings file: whether the fights answer a blocked shot, a left-alone attacker and the Harm Other level by one rule each.</summary>
public enum SharedFightAnswersMode : byte
{
    /// <summary>Today's rules: each fight keeps its own answer.</summary>
    Off,

    /// <summary>Today's rules act; where a shared rule would answer otherwise, one line names both answers.</summary>
    Report,

    /// <summary>The shared rules act.</summary>
    On,
}
