using UnityEngine;

namespace EmbeddedShrapnelOverhaul
{
    /// <summary>Visual material of one shard embedded in a limb.</summary>
    internal enum MaterialKind : byte
    {
        Wood = 0,
        Glass = 1,
        Metal = 2,
        Stalactite = 3
    }

    /// <summary>Where a shrapnel write came from. The byte value is also the client intent payload.</summary>
    internal enum DamageCause : byte
    {
        None = 0,
        GlassStep = 1,
        Bulb = 2,
        Gunshot = 3,
        MineBlast = 4,
        DynamiteBlast = 5,
        TurretBlast = 6,
        OtherBlast = 7,
        Needle = 8,
        LightGunshot = 9,
        Stalactite = 10
    }

    internal readonly struct MaterialOdds
    {
        internal readonly MaterialKind Kind;
        internal readonly float Share;

        internal MaterialOdds(MaterialKind kind, float share)
        {
            Kind = kind;
            Share = share;
        }
    }

    /// <summary>Number range and material odds for one kind of hit.</summary>
    internal sealed class ShardRule
    {
        internal readonly int Low;
        internal readonly int High;
        private readonly MaterialOdds[] _odds;

        internal ShardRule(int low, int high, params MaterialOdds[] odds)
        {
            Low = low;
            High = high;
            _odds = odds;
        }

        internal int DrawCount()
        {
            return Random.Range(Low, High + 1);
        }

        internal MaterialKind DrawKind()
        {
            if (_odds == null || _odds.Length == 0) return MaterialKind.Metal;
            float ticket = Random.value;
            float walked = 0f;
            for (int i = 0; i < _odds.Length; i++)
            {
                walked += _odds[i].Share;
                if (ticket <= walked || i == _odds.Length - 1) return _odds[i].Kind;
            }
            return _odds[_odds.Length - 1].Kind;
        }
    }

    /// <summary>The cause -> rule table. Values are the old 1.2.6 balance numbers.</summary>
    internal static class CauseTable
    {
        internal static readonly ShardRule GlassStep = new ShardRule(3, 5, new MaterialOdds(MaterialKind.Glass, 1f));
        internal static readonly ShardRule Bulb = new ShardRule(2, 4, new MaterialOdds(MaterialKind.Glass, 1f));
        internal static readonly ShardRule Gunshot = new ShardRule(4, 5, new MaterialOdds(MaterialKind.Metal, 1f));
        internal static readonly ShardRule LightGunshot = new ShardRule(1, 2, new MaterialOdds(MaterialKind.Metal, 1f));
        internal static readonly ShardRule Needle = new ShardRule(1, 1, new MaterialOdds(MaterialKind.Metal, 1f));
        internal static readonly ShardRule Stalactite = new ShardRule(1, 2, new MaterialOdds(MaterialKind.Stalactite, 1f));
        internal static readonly ShardRule DynamiteBlast = new ShardRule(4, 5, new MaterialOdds(MaterialKind.Wood, 1f));

        internal static readonly ShardRule MineBlast = new ShardRule(4, 5,
            new MaterialOdds(MaterialKind.Metal, 0.6f),
            new MaterialOdds(MaterialKind.Wood, 0.2f),
            new MaterialOdds(MaterialKind.Glass, 0.2f));

        internal static readonly ShardRule TurretBlast = new ShardRule(4, 5,
            new MaterialOdds(MaterialKind.Metal, 0.8f),
            new MaterialOdds(MaterialKind.Wood, 0.1f),
            new MaterialOdds(MaterialKind.Glass, 0.1f));

        internal static readonly ShardRule OtherBlast = new ShardRule(4, 5,
            new MaterialOdds(MaterialKind.Wood, 1f / 3f),
            new MaterialOdds(MaterialKind.Metal, 1f / 3f),
            new MaterialOdds(MaterialKind.Glass, 1f / 3f));

        internal static ShardRule RuleFor(DamageCause cause)
        {
            switch (cause)
            {
                case DamageCause.GlassStep: return GlassStep;
                case DamageCause.Bulb: return Bulb;
                case DamageCause.Gunshot: return Gunshot;
                case DamageCause.LightGunshot: return LightGunshot;
                case DamageCause.Needle: return Needle;
                case DamageCause.Stalactite: return Stalactite;
                case DamageCause.MineBlast: return MineBlast;
                case DamageCause.DynamiteBlast: return DynamiteBlast;
                case DamageCause.TurretBlast: return TurretBlast;
                case DamageCause.OtherBlast: return OtherBlast;
                default: return null;
            }
        }

        /// <summary>Blasts are host-only; a guest may only ask for these causes.</summary>
        internal static bool GuestMayReport(DamageCause cause)
        {
            switch (cause)
            {
                case DamageCause.GlassStep:
                case DamageCause.Bulb:
                case DamageCause.Gunshot:
                case DamageCause.LightGunshot:
                case DamageCause.Needle:
                case DamageCause.Stalactite:
                    return true;
                default:
                    return false;
            }
        }
    }
}
