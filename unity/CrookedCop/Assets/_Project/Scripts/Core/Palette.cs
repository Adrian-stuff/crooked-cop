// The art bible, and the one source of every colour in the game.
//
// Style:   Night transit map on a game table: a matte ink board, each line a softly glowing tube
//          in its own colour, chunky low-poly pawns. Noir, lit by signal colours.
// Palette: below; each colour is named for its job. Line colours come from map.json.
// Mood:    Cool moonlight from high on the left over a dark room; warm amber marks what matters
//          (Artifacts, exits, your picks); the line tubes carry the glow.
using UnityEngine;

namespace CrookedCop.Core
{
    public static class Palette
    {
        public static readonly Color Table = Hex("#0F1424");        // the room around the board
        public static readonly Color Board = Hex("#1C2539");        // board surface
        public static readonly Color BoardEdge = Hex("#2A3552");    // board rim
        public static readonly Color Station = Hex("#E8E2D4");      // station discs (bone)
        public static readonly Color Police = Hex("#3D7BE6");       // officer pawns, Police team
        public static readonly Color Heister = Hex("#E2483D");      // Heister pawns
        public static readonly Color Traitor = Hex("#9B5DE5");      // the Crooked Cop (only they see it)
        public static readonly Color Shadow = Hex("#0B0F1A");       // deep shade, outlines
        public static readonly Color Accent = Hex("#F2B134");       // Artifacts, exits, selection

        // Board marks
        public static readonly Color Candidate = Hex("#F2B134");    // a station you can pick now
        public static readonly Color Path = Hex("#FFE3A3");         // stations on the route you're building
        public static readonly Color Search = Hex("#19D3C5");       // a station you can search
        public static readonly Color Arrest = Hex("#FF5F57");       // a station you can arrest at

        // UI
        public static readonly Color Panel = Hex("#10162AF2");
        public static readonly Color PanelSolid = Hex("#10162A");
        public static readonly Color Button = Hex("#2A3552");
        public static readonly Color ButtonHover = Hex("#364466");
        public static readonly Color ButtonPrimary = Hex("#F2B134");
        public static readonly Color Ink = Hex("#E8E2D4");          // text on dark
        public static readonly Color InkSoft = Hex("#B8BED0");     // minor station labels
        public static readonly Color InkMuted = Hex("#8C93A8");
        public static readonly Color InkOnAccent = Hex("#1A1406");
        public static readonly Color Danger = Hex("#FF5F57");

        // Lighting
        public static readonly Color KeyLight = Hex("#D6E2FF");     // cool moonlight
        public static readonly Color AmbientSky = Hex("#2B3A63");
        public static readonly Color AmbientEquator = Hex("#1A2033");
        public static readonly Color AmbientGround = Hex("#1A120C");

        // One colour per seat, in join order (same as the web client's src/game/identity.ts).
        static readonly Color[] Seats =
        {
            Hex("#3D7BFF"), Hex("#FFC21A"), Hex("#19D3C5"), Hex("#FF5FA2"),
            Hex("#7B5CFF"), Hex("#FF7A1A"), Hex("#F2F4F8"), Hex("#A0662F"),
        };

        public static Color Seat(int seat) => seat < 0 ? Hex("#5B6474") : Seats[seat % Seats.Length];

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
