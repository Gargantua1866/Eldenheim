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

        /// <summary>Up in the air by the pose: blows below the hips pass under, as in a jump.</summary>
        public static bool Raised(Player p, float low) => Shapes(p) && low > Consts.JUMP_CLEARANCE;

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
