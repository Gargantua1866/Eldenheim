namespace Eldenheim.Sim
{
    /// <summary>
    /// Where blows find a caster: as high and as low as the cast's own pose has the body (Aspects of the Crucible: Thorns curls up under a
    /// draugr's swing, Messmer's Orb leaves the ground). The physical body only gets lower with it, as crouched, and never leaves the ground.
    /// </summary>
    public static class CastBody
    {
        /// <summary>The middle of the head over its bone (m), and how thick the body is about its head's, neck's, hips', knees', ankles' and toes' places.</summary>
        public const float HeadMiddle = 0.11f, Head = 0.12f, Neck = 0.1f, Hips = 0.15f, Knee = 0.08f, Ankle = 0.1f, Toe = 0.04f;
        /// <summary>This much lower than standing is a duck: less is how casts sway.</summary>
        private const float Ducks = 0.2f;

        /// <summary>Its pose counts: in a cast on the ground. (In a jump the jump's own rules do. Whatever ends the cast ends this.)</summary>
        public static bool Shapes(Player p) => p != null && p.State == StateKind.Act && Player.IsCast(p.Act.Id) && !Player.IsFailedCast(p.Act.Id) && !p.Airborne();

        /// <summary>
        /// Wrath of Gold, Wrath from Afar, Agheel's Flame and the breaths cast as it is: their poses leave the ground, but blows find them as if they stood on it.
        /// (Jumped into, the jump's own rules go.)
        /// </summary>
        private static readonly int[] Grounded = { 6410, 2006690, 7001, 7021, 7031, 7041, 2007020 };

        /// <summary>Up in the air by the pose: blows that don't reach that high pass under (Under).</summary>
        public static bool Raised(Player p, float low) => Shapes(p) && low > Consts.JUMP_CLEARANCE && System.Array.IndexOf(Grounded, p.Casting) < 0;

        /// <summary>As tall as this (m), a greydwarf brute (2.6), a draugr elite (2.5) or a seeker soldier (2.2), an enemy strikes a raised caster wherever its blow reaches them.</summary>
        private const float Tall = 2.2f;
        /// <summary>From the soles up to the hips: how far up a shorter one's has to go, as in a jump (a greydwarf's ends 1.4 m up, a skeleton's 1.8).</summary>
        private const float HipsUp = 0.8f;

        /// <summary>Whether a blow that goes up to there passes under a caster raised to low (both from the caster's place, m), by one this tall.</summary>
        public static bool Under(float low, float top, float tall) => top < low + (tall >= Tall ? 0f : HipsUp);

        /// <summary>From where to where blows meet it, its pose reaching from low to high; false: as it stands. least: the lowest the physical body gets.</summary>
        public static bool Fit(Player p, float low, float high, float stand, float least, out float from, out float to)
        {
            (from, to) = (0f, stand);
            if (!Shapes(p) || !Raised(p, low) && high > stand - Ducks)
            {
                return false;
            }
            (from, to) = Raised(p, low) ? (low, high) : (0f, F.Max(high, least));
            return true;
        }
    }
}
