// The art bible, and the one source of every colour in the game.
//
// Style:   The web client's transit map, seen from just above: a near-black board, the web's
//          glowing rail art, white station tiles, shield and diamond tokens. Flat and readable.
// Palette: the web palette (src/index.css); each colour is named for its job. Line colours come
//          from map.json and the rail PNGs.
// Mood:    Night-time noir; gold marks what matters (Artifacts, your picks), yellow marks exits.
using UnityEngine;

namespace CrookedCop.Core
{
    public static class Palette
    {
        public static readonly Color Table = Hex("#1C1E25");        // the room around the board (--bg)
        public static readonly Color Board = Hex("#0F1116");        // board surface (--board)
        public static readonly Color BoardEdge = Hex("#3D424F");    // card outlines (--line)
        public static readonly Color Station = Hex("#FFFFFF");      // station tiles
        public static readonly Color Police = Hex("#3D7BE6");       // Police team
        public static readonly Color Heister = Hex("#E0413F");      // Heister token frame
        public static readonly Color Traitor = Hex("#4FC06C");      // Crooked Cop token frame (only they see it)
        public static readonly Color Shadow = Hex("#0B0D11");       // token outlines, tag backs
        public static readonly Color Accent = Hex("#D4A24C");       // Artifacts, your picks (--gold)
        public static readonly Color Exit = Hex("#F7E11B");         // exit rings

        // Board marks
        public static readonly Color Candidate = Hex("#D4A24C");    // a station you can pick now
        public static readonly Color Search = Hex("#4AA3FF");       // a station you can search (--search)
        public static readonly Color Arrest = Hex("#FF4D4D");       // a station you can arrest at

        // UI
        public static readonly Color Panel = Hex("#252831");        // --panel (opaque: in linear colour even 5% see-through shows)
        public static readonly Color PanelSolid = Hex("#252831");
        public static readonly Color Button = Hex("#2E323D");       // --panel-2
        public static readonly Color ButtonHover = Hex("#3D424F");
        public static readonly Color ButtonPrimary = Hex("#D4A24C");
        public static readonly Color Ink = Hex("#F2E8D5");          // headings, labels (--cream)
        public static readonly Color InkSoft = Hex("#ECE6DA");      // body text (--text)
        public static readonly Color InkMuted = Hex("#9AA3B2");     // --muted
        public static readonly Color InkOnAccent = Hex("#1A1406");
        public static readonly Color Danger = Hex("#FF4D4D");

        // One colour per seat, in join order (same as the web client's src/game/identity.ts).
        static readonly Color[] Seats =
        {
            Hex("#3D7BFF"), Hex("#FFC21A"), Hex("#19D3C5"), Hex("#FF5FA2"),
            Hex("#7B5CFF"), Hex("#FF7A1A"), Hex("#F2F4F8"), Hex("#A0662F"),
        };

        public static Color Seat(int seat) => seat < 0 ? Hex("#5B6474") : Seats[seat % Seats.Length];

        // Text colour that reads on each seat colour (identity.ts `ink`).
        static readonly Color[] SeatInks =
        {
            Hex("#FFFFFF"), Hex("#1A1406"), Hex("#04201E"), Hex("#2A0615"),
            Hex("#FFFFFF"), Hex("#220D00"), Hex("#1A1D24"), Hex("#FFFFFF"),
        };

        public static Color SeatInk(int seat) => seat < 0 ? Color.white : SeatInks[seat % SeatInks.Length];

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
