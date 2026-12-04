// A player's token, drawn like the web's (Token.tsx, Board.tsx): shape says the role (officers a
// shield, Heisters a diamond), colour says the person (their seat colour), with their initials or
// Heister label, a name tag, a dashed gold halo on your own token, a pulsing ring on the officer
// whose turn it is, a carried-Artifacts badge and handcuffs when arrested. It slides to new stations.
using CrookedCop.Core;
using TMPro;
using UnityEngine;

namespace CrookedCop.Board
{
    public class PawnView : MonoBehaviour
    {
        const float TokenScale = 1.2f; // Board.tsx draws tokens at scale(1.2)

        Role shownRole = (Role)(-1);
        Transform body;
        SpriteRenderer frame, fill, edge, crest, halo, haloFill, turnRing, carryDisc, tagBack, tagEdge;
        SpriteRenderer[] cuffs;
        TextMeshPro text, carryText, nameTag;
        BoardView board;
        Vector3 from, to;
        float moveT = 1f, moveSeconds = 0.4f;
        bool placed;

        // Where the token is going (or is): the camera follows this for your own token.
        public Vector3 Target => to;

        public void Show(BoardView b, PublicPlayer p, int seat, bool me, bool turn, int order)
        {
            board = b;
            if (p.Role != shownRole) Rebuild(p.Role);

            var heister = p.Role == Role.Heister;
            frame.color = heister ? Palette.Heister : p.Role == Role.Traitor ? Palette.Traitor : Palette.Shadow;
            fill.color = Palette.Seat(seat);
            text.text = TokenText(p);
            text.color = Palette.SeatInk(seat);
            if (crest != null) crest.color = WithAlpha(Palette.SeatInk(seat), 0.35f);

            halo.gameObject.SetActive(me);
            haloFill.gameObject.SetActive(me);
            turnRing.gameObject.SetActive(turn);

            var carried = heister ? p.Carried ?? 0 : 0;
            carryDisc.gameObject.SetActive(carried > 0);
            carryText.text = carried > 0 ? carried.ToString() : "";

            var arrested = p.Status == PlayerStatus.Arrested;
            foreach (var c in cuffs) c.gameObject.SetActive(arrested);

            var name = p.Name.Length > 11 ? p.Name.Substring(0, 10) + "…" : p.Name;
            nameTag.text = name;
            nameTag.color = me ? Palette.Accent : Palette.Ink;
            var tagW = (name.Length * 10.5f + 24f) * BoardView.Scale;
            tagBack.size = new Vector2(tagW, 0.28f);
            tagEdge.size = new Vector2(tagW + 0.05f, 0.33f);
            tagEdge.color = Palette.Seat(seat);

            SetOrder(order);
        }

        void SetOrder(int baseOrder)
        {
            halo.sortingOrder = haloFill.sortingOrder = turnRing.sortingOrder = baseOrder;
            frame.sortingOrder = baseOrder + 1;
            fill.sortingOrder = baseOrder + 2;
            edge.sortingOrder = baseOrder + 3;
            if (crest != null) crest.sortingOrder = baseOrder + 4;
            text.GetComponent<MeshRenderer>().sortingOrder = baseOrder + 5;
            foreach (var c in cuffs) c.sortingOrder = baseOrder + 6;
            carryDisc.sortingOrder = baseOrder + 6;
            carryText.GetComponent<MeshRenderer>().sortingOrder = baseOrder + 7;
            tagEdge.sortingOrder = baseOrder + 6;
            tagBack.sortingOrder = baseOrder + 7;
            nameTag.GetComponent<MeshRenderer>().sortingOrder = baseOrder + 8;
        }

        void Rebuild(Role role)
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            shownRole = role;
            var shape = role == Role.Heister ? "diamond" : "shield";

            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            body.localPosition = new Vector3(0, 0.01f, 0);
            body.localScale = Vector3.one * TokenScale;

            haloFill = BoardView.Flat(body, "HaloFill", BoardView.Art("tokens/disc"), 0, WithAlpha(Palette.Accent, 0.13f));
            haloFill.transform.localScale = Vector3.one * (42f / 31f);
            halo = BoardView.Flat(body, "Halo", BoardView.Art("tokens/ring-dashed"), 0, Palette.Accent);
            halo.transform.localScale = Vector3.one * (42f / 31f);
            turnRing = BoardView.Flat(body, "TurnRing", BoardView.Art("tokens/ring"), 0, Palette.Search);
            turnRing.transform.localScale = Vector3.one * (46f / 31f);

            frame = BoardView.Flat(body, "Frame", BoardView.Art($"tokens/{shape}-frame"), 0);
            fill = BoardView.Flat(body, "Fill", BoardView.Art($"tokens/{shape}-fill"), 0);
            edge = BoardView.Flat(body, "Edge", BoardView.Art($"tokens/{shape}-edge"), 0, Color.white);
            crest = role == Role.Heister ? null : BoardView.Flat(body, "Crest", BoardView.Art("tokens/shield-crest"), 0);

            text = board.FlatText(body, "Text", "", role == Role.Heister ? 23f : 25f, Color.white, 0);
            text.alignment = TextAlignmentOptions.Baseline;
            text.fontStyle = FontStyles.Normal;
            text.transform.localPosition = new Vector3(0, 0.002f, -(role == Role.Heister ? 8f : 9f) * BoardView.Scale);

            // Handcuffs: a red cross with a dark outline (Board.tsx .cuffs).
            cuffs = new SpriteRenderer[4];
            for (var i = 0; i < 4; i++)
            {
                var dark = i < 2;
                var c = BoardView.Flat(body, "Cuff", BoardView.Square, 0, dark ? Palette.Shadow : Palette.Danger);
                c.transform.localRotation = Quaternion.Euler(90f, 0f, i % 2 == 0 ? 45f : -45f);
                c.transform.localScale = new Vector3(0.62f, dark ? 0.11f : 0.06f, 1f);
                c.transform.localPosition = new Vector3(0, dark ? 0.003f : 0.004f, 0);
                cuffs[i] = c;
            }

            // Carried Artifacts: a gold coin at the top right with the count.
            carryDisc = BoardView.Flat(body, "Carry", BoardView.Art("tokens/disc"), 0, Palette.Accent);
            carryDisc.transform.localScale = Vector3.one * (13f / 31f);
            carryDisc.transform.localPosition = new Vector3(0.26f, 0.003f, 0.26f);
            carryText = board.FlatText(body, "CarryText", "", 17f, Palette.InkOnAccent, 0);
            carryText.alignment = TextAlignmentOptions.Baseline;
            carryText.transform.localPosition = new Vector3(0.26f, 0.004f, 0.26f - 0.06f);

            // Name tag under the token: a dark pill edged in the seat colour.
            var tagRoot = new GameObject("Tag").transform;
            tagRoot.SetParent(transform, false);
            tagRoot.localPosition = new Vector3(0, 0.02f, -0.60f * TokenScale);
            tagEdge = BoardView.Flat(tagRoot, "Edge", BoardView.Art("tokens/pill"), 0);
            tagEdge.drawMode = SpriteDrawMode.Sliced;
            tagBack = BoardView.Flat(tagRoot, "Back", BoardView.Art("tokens/pill"), 0, WithAlpha(Palette.Shadow, 0.9f));
            tagBack.drawMode = SpriteDrawMode.Sliced;
            nameTag = board.FlatText(tagRoot, "Name", "", 18f, Palette.Ink, 0);
            nameTag.transform.localPosition = new Vector3(0, 0.002f, -0.06f);
            nameTag.alignment = TextAlignmentOptions.Baseline;
        }

        static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        // Two letters, so "Ana" and "Alex" still differ; Heisters show H1 / H2 (identity.ts tokenText).
        static string TokenText(PublicPlayer p)
        {
            if (p.Role == Role.Heister && !string.IsNullOrEmpty(p.Label)) return p.Label;
            var words = (p.Name ?? "?").Trim().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1) return ($"{words[0][0]}{words[1][0]}").ToUpperInvariant();
            var w = words.Length > 0 ? words[0] : "?";
            return char.ToUpperInvariant(w[0]) + (w.Length > 1 ? char.ToLowerInvariant(w[1]).ToString() : "");
        }

        public void MoveTo(Vector3 pos)
        {
            if (!placed)
            {
                placed = true;
                from = to = pos;
                transform.localPosition = pos;
                return;
            }
            if ((pos - to).sqrMagnitude < 0.0001f) return;
            from = transform.localPosition;
            to = pos;
            moveT = 0f;
            // The web slides 2.2 ms per board unit, between 0.32 s and 2.4 s.
            moveSeconds = Mathf.Clamp(Vector3.Distance(from, to) / BoardView.Scale * 0.0022f, 0.32f, 2.4f);
        }

        void Update()
        {
            if (moveT < 1f)
            {
                moveT = Mathf.Min(1f, moveT + Time.deltaTime / moveSeconds);
                // cubic-bezier(.45,0,.25,1): slow start, slow end.
                var e = moveT < 0.5f ? 4f * moveT * moveT * moveT : 1f - Mathf.Pow(-2f * moveT + 2f, 3f) / 2f;
                transform.localPosition = Vector3.Lerp(from, to, e);
            }
            if (halo != null && halo.gameObject.activeSelf) halo.transform.Rotate(0f, 0f, -45f * Time.deltaTime, Space.Self);
            if (turnRing != null && turnRing.gameObject.activeSelf)
            {
                // .turn-ring: grows and fades out every 1.4 s.
                var k = Time.time % 1.4f / 1.4f;
                turnRing.transform.localScale = Vector3.one * (46f / 31f) * (1f + 0.3f * k);
                turnRing.color = WithAlpha(Palette.Search, 1f - k);
            }
        }
    }
}
