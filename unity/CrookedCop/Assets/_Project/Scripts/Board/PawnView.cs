// A player's pawn: an officer's badge-capped figure or a Heister's diamond, on a seat-colour base.
using CrookedCop.Core;
using TMPro;
using UnityEngine;

namespace CrookedCop.Board
{
    public class PawnView : MonoBehaviour
    {
        const float MoveSeconds = 0.45f;

        Role shownRole = (Role)(-1);
        Transform body;
        TextMeshPro nameTag;
        Renderer baseRing;
        Vector3 from, to;
        float moveT = 1f;
        bool placed;

        public Vector3 Target => to;

        public void Show(BoardView board, PublicPlayer p, int seat, bool isMe)
        {
            var role = p.Role;
            if (role != shownRole) Rebuild(board, role, isMe);
            baseRing.sharedMaterial = board.Tinted(board.PawnMaterial, Palette.Seat(seat), isMe ? 0.8f : 0.25f);
            nameTag.text = TokenText(p);
            // Out of play: arrested or escaped pawns lie down.
            body.localRotation = p.Status == PlayerStatus.Active ? Quaternion.identity : Quaternion.Euler(0, 0, 80);
        }

        void Rebuild(BoardView board, Role role, bool isMe)
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            shownRole = role;

            baseRing = Prim(PrimitiveType.Cylinder, "Base", new Vector3(0.3f, 0.025f, 0.3f), new Vector3(0, 0.1f, 0), board.PawnMaterial, transform).GetComponent<Renderer>();
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            body.localPosition = new Vector3(0, 0.12f, 0);

            if (role == Role.Heister)
            {
                var mat = board.Tinted(board.PawnMaterial, Palette.Heister, 0.35f);
                var gem = Prim(PrimitiveType.Cube, "Diamond", Vector3.one * 0.2f, new Vector3(0, 0.2f, 0), mat, body);
                gem.transform.localRotation = Quaternion.Euler(45, 0, 45);
                gem.transform.localScale = new Vector3(0.2f, 0.26f, 0.2f);
            }
            else
            {
                // Officers. Only the Crooked Cop's own pawn shows violet; everyone else sees blue.
                var c = role == Role.Traitor && isMe ? Palette.Traitor : Palette.Police;
                var mat = board.Tinted(board.PawnMaterial, c, 0.2f);
                Prim(PrimitiveType.Capsule, "Body", new Vector3(0.17f, 0.15f, 0.17f), new Vector3(0, 0.15f, 0), mat, body);
                Prim(PrimitiveType.Sphere, "Head", Vector3.one * 0.14f, new Vector3(0, 0.36f, 0), mat, body);
                var cap = Prim(PrimitiveType.Cylinder, "Cap", new Vector3(0.17f, 0.025f, 0.17f), new Vector3(0, 0.43f, 0.01f), board.Tinted(board.PawnMaterial, Palette.Shadow), body);
                cap.transform.localRotation = Quaternion.Euler(-8, 0, 0);
            }

            var label = new GameObject("Tag");
            label.transform.SetParent(transform, false);
            label.transform.localPosition = new Vector3(0, 0.72f, 0);
            nameTag = label.AddComponent<TextMeshPro>();
            if (board.LabelFont != null) nameTag.font = board.LabelFont;
            nameTag.fontSize = 2.2f;
            nameTag.fontStyle = FontStyles.Bold;
            nameTag.alignment = TextAlignmentOptions.Center;
            nameTag.color = Palette.Ink;
            nameTag.outlineWidth = 0.25f;
            nameTag.outlineColor = Palette.Shadow;
            nameTag.rectTransform.sizeDelta = new Vector2(2f, 0.5f);
        }

        static GameObject Prim(PrimitiveType type, string name, Vector3 scale, Vector3 pos, Material mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            go.transform.localPosition = pos;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        // Two letters, so "Ana" and "Alex" still differ; Heisters show H1 / H2.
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
        }

        void Update()
        {
            if (moveT < 1f)
            {
                moveT = Mathf.Min(1f, moveT + Time.deltaTime / MoveSeconds);
                var e = 1f - Mathf.Pow(1f - moveT, 3f); // ease out
                var p = Vector3.Lerp(from, to, e);
                p.y += Mathf.Sin(moveT * Mathf.PI) * 0.35f; // a little hop between stations
                transform.localPosition = p;
            }
            // Idle breathing, so pawns never look like statues.
            if (body != null) body.localScale = new Vector3(1f, 1f + Mathf.Sin(Time.time * 3.8f + (GetHashCode() % 100)) * 0.025f, 1f);
            // Name tags face the camera.
            var cam = Camera.main;
            if (nameTag != null && cam != null) nameTag.transform.rotation = Quaternion.LookRotation(nameTag.transform.position - cam.transform.position);
        }
    }
}
