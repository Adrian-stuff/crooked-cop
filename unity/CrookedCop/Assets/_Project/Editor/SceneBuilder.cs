// Builds Assets/_Project/Scenes/Main.unity from scratch: materials and post-processing from the
// art bible (Palette.cs), lighting, the Cinemachine board camera, the board, and the uGUI screens.
// Run it from the menu (Crooked Cop > Rebuild Main Scene) or `CrookedCop.EditorTools.SceneBuilder.Build()`.
// Rebuilding replaces the scene, so make scene changes here rather than by hand.
using CrookedCop.Board;
using CrookedCop.Core;
using CrookedCop.Net;
using CrookedCop.UI;
using TMPro;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace CrookedCop.EditorTools
{
    public static class SceneBuilder
    {
        const string Root = "Assets/_Project";
        const string ScenePath = Root + "/Scenes/Main.unity";

        [MenuItem("Crooked Cop/Rebuild Main Scene")]
        public static string Build()
        {
            if (TMP_Settings.defaultFontAsset == null) return "Import TMP Essentials first.";

            var mats = BuildMaterials();
            var profile = BuildVolumeProfile();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------- Light and atmosphere ----------
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Palette.Table;
            RenderSettings.fogStartDistance = 22f;
            RenderSettings.fogEndDistance = 45f;

            var key = new GameObject("Key Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = Palette.KeyLight;
            key.intensity = 1.6f;
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            // ---------- Camera ----------
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Table;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 80f;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.renderShadows = true;
            camGo.AddComponent<CinemachineBrain>();

            var focus = new GameObject("BoardFocus").transform;

            var vcam = new GameObject("BoardCam").AddComponent<CinemachineCamera>();
            vcam.Follow = focus;
            vcam.LookAt = focus;
            vcam.Lens.FieldOfView = 40f;
            vcam.Lens.NearClipPlane = 0.1f;
            vcam.Lens.FarClipPlane = 80f;
            var orbit = vcam.gameObject.AddComponent<CinemachineOrbitalFollow>();
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbit.Radius = 16f;
            orbit.HorizontalAxis.Value = 0f;
            orbit.VerticalAxis.Value = 62f;
            orbit.TrackerSettings.PositionDamping = new Vector3(0.35f, 0.35f, 0.35f);
            vcam.gameObject.AddComponent<CinemachineRotationComposer>().Damping = new Vector2(0.3f, 0.3f);

            // ---------- Game objects ----------
            new GameObject("GameSession").AddComponent<GameSession>();

            var boardGo = new GameObject("Board");
            var board = boardGo.AddComponent<BoardView>();
            SetRefs(board, ("boardMaterial", mats.board), ("stationMaterial", mats.station), ("lineMaterial", mats.line),
                ("pawnMaterial", mats.pawn), ("markMaterial", mats.mark), ("labelFont", TMP_Settings.defaultFontAsset));
            var input = boardGo.AddComponent<BoardInput>();
            SetRefs(input, ("board", board), ("focus", focus), ("orbit", orbit));

            var game = new GameObject("Game").AddComponent<GameController>();
            SetRefs(game, ("board", board), ("input", input));

            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();

            BuildUi(game, input);

            // Load the profile by path at the end: the asset re-imports during the build, which
            // would otherwise leave the Volume pointing at a replaced object.
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{Root}/Settings/BoardVolume.asset");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            return "Built " + ScenePath;
        }

        // ---------- Materials and post-processing ----------

        struct Mats { public Material board, station, line, pawn, mark; }

        static Mats BuildMaterials()
        {
            var lit = GraphicsSettings.currentRenderPipeline.defaultMaterial;
            Material Make(string name, Color c, float smooth, bool emissive)
            {
                var path = $"{Root}/Materials/{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(lit);
                    AssetDatabase.CreateAsset(m, path);
                }
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Smoothness", smooth);
                if (emissive)
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    m.SetColor("_EmissionColor", name == "M_Station" ? c * 0.35f : c);
                }
                EditorUtility.SetDirty(m);
                return m;
            }
            var mats = new Mats
            {
                board = Make("M_Board", Palette.Board, 0.25f, false),
                station = Make("M_Station", Palette.Station, 0.4f, true),
                line = Make("M_LineGlow", Palette.Accent, 0.6f, true),
                pawn = Make("M_Pawn", Palette.Station, 0.45f, true),
                mark = Make("M_Mark", Palette.Candidate, 0.2f, true),
            };
            AssetDatabase.SaveAssets();
            return mats;
        }

        static VolumeProfile BuildVolumeProfile()
        {
            var path = $"{Root}/Settings/BoardVolume.asset";
            System.IO.Directory.CreateDirectory($"{Root}/Settings");
            var old = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (old != null) AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.7f);
            bloom.threshold.Override(0.95f);
            bloom.scatter.Override(0.65f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.28f);
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(12f);
            color.contrast.Override(8f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<VolumeProfile>(path); // the saved asset, so the scene keeps the reference

        }

        static void SetRefs(Object target, params (string field, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in refs)
            {
                var p = so.FindProperty(field);
                if (p == null) throw new System.Exception($"{target.GetType().Name} has no field {field}");
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- UI ----------

        static TMP_DefaultControls.Resources UiResources => new TMP_DefaultControls.Resources
        {
            standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
            background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
            inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
            knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
            checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
            dropdown = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd"),
            mask = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd"),
        };

        static void BuildUi(GameController game, BoardInput input)
        {
            var canvasGo = new GameObject("UI");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var root = canvasGo.transform;
            var ui = canvasGo.AddComponent<GameUI>();

            // Home
            var home = Panel(root, "HomePanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.35f));
            var homeCard = Card(home, "Card", new Vector2(720, 640));
            var title = Text(homeCard, "Title", "THE CROOKED COP", 60, Palette.Accent, FontStyles.Bold);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Place(title, 0.5f, 1f, new Vector2(0, -70), new Vector2(660, 80));
            var sub = Text(homeCard, "Subtitle", "A hidden-role chase across the city's transit map.", 26, Palette.InkMuted);
            Place(sub, 0.5f, 1f, new Vector2(0, -130), new Vector2(660, 40));
            var nameIn = Input(homeCard, "NameInput", "Your name", new Vector2(0, -230));
            var codeIn = Input(homeCard, "CodeInput", "Room code (to join)", new Vector2(0, -330));
            var create = Button(homeCard, "CreateButton", "Create room", true);
            Place(create, 0.5f, 0f, new Vector2(-150, 90), new Vector2(280, 88));
            var join = Button(homeCard, "JoinButton", "Join room", false);
            Place(join, 0.5f, 0f, new Vector2(150, 90), new Vector2(280, 88));

            // Lobby
            var lobby = Panel(root, "LobbyPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.35f));
            var lobbyCard = Card(lobby, "Card", new Vector2(820, 760));
            var roomLabel = Text(lobbyCard, "RoomLabel", "ROOM CODE", 24, Palette.InkMuted, FontStyles.Bold);
            Place(roomLabel, 0.5f, 1f, new Vector2(0, -60), new Vector2(700, 36));
            var code = Text(lobbyCard, "Code", "ABCD", 110, Palette.Accent, FontStyles.Bold);
            code.characterSpacing = 30;
            Place(code, 0.5f, 1f, new Vector2(0, -150), new Vector2(700, 130));
            var players = Text(lobbyCard, "Players", "", 32, Palette.Ink);
            players.alignment = TextAlignmentOptions.TopLeft;
            Place(players, 0.5f, 1f, new Vector2(0, -400), new Vector2(620, 320));
            var hint = Text(lobbyCard, "Hint", "", 24, Palette.InkMuted);
            Place(hint, 0.5f, 0f, new Vector2(0, 190), new Vector2(740, 90));
            var start = Button(lobbyCard, "StartButton", "Start game", true);
            Place(start, 0.5f, 0f, new Vector2(-150, 80), new Vector2(280, 88));
            var lobbyLeave = Button(lobbyCard, "LeaveButton", "Leave", false);
            Place(lobbyLeave, 0.5f, 0f, new Vector2(150, 80), new Vector2(280, 88));

            // HUD
            var hud = Panel(root, "HudPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0));
            hud.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            var top = Panel(hud, "TopBar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -170), Vector2.zero, Palette.Panel);
            var phase = Text(top, "Phase", "Round 1 of 15 · Setup", 30, Palette.Ink, FontStyles.Bold);
            phase.alignment = TextAlignmentOptions.Left;
            Place(phase, 0f, 1f, new Vector2(40, -50), new Vector2(700, 60), new Vector2(0, 0.5f));
            var timer = Text(top, "Timer", "0:45", 60, Palette.Ink, FontStyles.Bold);
            Place(timer, 0.5f, 1f, new Vector2(0, -50), new Vector2(240, 80));
            var leave = Button(top, "LeaveButton", "Leave", false);
            Place(leave, 1f, 1f, new Vector2(-40, -50), new Vector2(160, 64), new Vector2(1, 0.5f));
            var goal = Text(top, "Goal", "", 26, Palette.Ink);
            Place(goal, 0.5f, 0f, new Vector2(0, 40), new Vector2(1760, 60));

            var hover = Text(hud, "Hover", "", 30, Palette.Accent, FontStyles.Bold);
            Place(hover, 0.5f, 1f, new Vector2(0, -205), new Vector2(900, 44));

            var envPanel = Panel(hud, "EnvelopesPanel", new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, Vector2.zero, Palette.Panel);
            Place(envPanel, 1f, 0.5f, new Vector2(-32, 30), new Vector2(520, 560), new Vector2(1, 0.5f));
            var envHead = Text(envPanel, "Heading", "YOUR ENVELOPES", 22, Palette.InkMuted, FontStyles.Bold);
            envHead.alignment = TextAlignmentOptions.Left;
            Place(envHead, 0f, 1f, new Vector2(24, -30), new Vector2(470, 32), new Vector2(0, 0.5f));
            var envelopes = Text(envPanel, "Envelopes", "", 22, Palette.Ink);
            envelopes.alignment = TextAlignmentOptions.TopLeft;
            envelopes.overflowMode = TextOverflowModes.Ellipsis;
            Place(envelopes, 0.5f, 0.5f, new Vector2(0, -24), new Vector2(472, 488));

            var logPanel = Panel(hud, "LogPanel", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Palette.Panel);
            Place(logPanel, 0f, 0f, new Vector2(32, 200), new Vector2(560, 300), new Vector2(0, 0));
            var logHead = Text(logPanel, "Heading", "DISPATCH LOG", 22, Palette.InkMuted, FontStyles.Bold);
            logHead.alignment = TextAlignmentOptions.Left;
            Place(logHead, 0f, 1f, new Vector2(24, -30), new Vector2(500, 32), new Vector2(0, 0.5f));
            var log = Text(logPanel, "Log", "", 20, Palette.Ink);
            log.alignment = TextAlignmentOptions.BottomLeft;
            log.overflowMode = TextOverflowModes.Truncate;
            Place(log, 0.5f, 0.5f, new Vector2(0, -20), new Vector2(512, 236));

            // The turn line sits on its own pill, so it stays readable over any part of the board.
            var turnPill = Panel(hud, "TurnPill", new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, Vector2.zero, Palette.Panel);
            Place(turnPill, 0.5f, 0f, new Vector2(0, 170), new Vector2(1100, 64));
            var turn = Text(turnPill, "Turn", "", 30, Palette.Ink, FontStyles.Bold);
            Place(turn, 0.5f, 0.5f, Vector2.zero, new Vector2(1060, 56));

            var bar = new GameObject("ActionBar", typeof(RectTransform)).GetComponent<RectTransform>();
            bar.SetParent(hud, false);
            Place(bar, 0.5f, 0f, new Vector2(0, 80), new Vector2(1240, 100));
            var layout = bar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            layout.spacing = 16;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            UnityEngine.UI.Button BarButton(string n, string label, bool primary)
            {
                var b = Button(bar, n, label, primary);
                b.sizeDelta = new Vector2(220, 92);
                return b.GetComponent<UnityEngine.UI.Button>();
            }
            var move = BarButton("MoveButton", "Move", false);
            var express = BarButton("ExpressButton", "Express", false);
            var search = BarButton("SearchButton", "Search", false);
            var arrest = BarButton("ArrestButton", "Arrest", false);
            var finish = BarButton("FinishButton", "End turn", true);

            var zoomIn = Button(hud, "ZoomIn", "+", false);
            Place(zoomIn, 1f, 0f, new Vector2(-32, 290), new Vector2(88, 88), new Vector2(1, 0));
            var zoomOut = Button(hud, "ZoomOut", "−", false);
            Place(zoomOut, 1f, 0f, new Vector2(-32, 190), new Vector2(88, 88), new Vector2(1, 0));
            var center = Button(hud, "Recenter", "◎", false);
            Place(center, 1f, 0f, new Vector2(-32, 90), new Vector2(88, 88), new Vector2(1, 0));

            // End
            var end = Panel(hud, "EndPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.55f));
            var endCard = Card(end, "Card", new Vector2(860, 520));
            var endTitle = Text(endCard, "Title", "", 64, Palette.Accent, FontStyles.Bold);
            Place(endTitle, 0.5f, 1f, new Vector2(0, -90), new Vector2(800, 90));
            var endReason = Text(endCard, "Reason", "", 30, Palette.Ink);
            Place(endReason, 0.5f, 0.5f, new Vector2(0, 10), new Vector2(760, 200));
            var rematch = Button(endCard, "RematchButton", "Play again", true);
            Place(rematch, 0.5f, 0f, new Vector2(-150, 80), new Vector2(280, 88));
            var endLeave = Button(endCard, "LeaveButton", "Leave", false);
            Place(endLeave, 0.5f, 0f, new Vector2(150, 80), new Vector2(280, 88));

            // Toast (above everything)
            var toast = Panel(root, "Toast", new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, Vector2.zero, Palette.PanelSolid);
            Place(toast, 0.5f, 0f, new Vector2(0, 250), new Vector2(1000, 70));
            var toastText = Text(toast, "Text", "", 28, Palette.Ink);
            Place(toastText, 0.5f, 0.5f, Vector2.zero, new Vector2(960, 64));
            toast.gameObject.SetActive(false);

            SetRefs(ui, ("game", game), ("boardInput", input),
                ("homePanel", home.gameObject), ("lobbyPanel", lobby.gameObject), ("hudPanel", hud.gameObject), ("endPanel", end.gameObject),
                ("nameInput", nameIn), ("codeInput", codeIn),
                ("createButton", create.GetComponent<UnityEngine.UI.Button>()), ("joinButton", join.GetComponent<UnityEngine.UI.Button>()),
                ("lobbyCode", code), ("lobbyPlayers", players), ("lobbyHint", hint),
                ("startButton", start.GetComponent<UnityEngine.UI.Button>()), ("lobbyLeaveButton", lobbyLeave.GetComponent<UnityEngine.UI.Button>()),
                ("phaseText", phase), ("timerText", timer), ("goalText", goal), ("turnText", turn),
                ("envelopesText", envelopes), ("logText", log), ("hoverText", hover),
                ("moveButton", move), ("expressButton", express), ("searchButton", search), ("arrestButton", arrest), ("finishButton", finish),
                ("hudLeaveButton", leave.GetComponent<UnityEngine.UI.Button>()),
                ("zoomInButton", zoomIn.GetComponent<UnityEngine.UI.Button>()), ("zoomOutButton", zoomOut.GetComponent<UnityEngine.UI.Button>()),
                ("recenterButton", center.GetComponent<UnityEngine.UI.Button>()),
                ("endTitle", endTitle), ("endReason", endReason),
                ("rematchButton", rematch.GetComponent<UnityEngine.UI.Button>()), ("endLeaveButton", endLeave.GetComponent<UnityEngine.UI.Button>()),
                ("toastText", toastText));
        }

        static RectTransform Panel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            return rt;
        }

        static RectTransform Card(Transform parent, string name, Vector2 size)
        {
            var rt = Panel(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Palette.Panel);
            rt.sizeDelta = size;
            var outline = rt.gameObject.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = Palette.BoardEdge;
            outline.effectDistance = new Vector2(2, -2);
            return rt;
        }

        static void Place(Component c, float ax, float ay, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        static RectTransform Button(Transform parent, string name, string label, bool primary)
        {
            var go = TMP_DefaultControls.CreateButton(UiResources);
            go.name = name;
            go.transform.SetParent(parent, false);
            var b = go.GetComponent<UnityEngine.UI.Button>();
            b.image.color = primary ? Palette.ButtonPrimary : Palette.Button;
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            colors.colorMultiplier = 1.2f;
            b.colors = colors;
            var t = go.GetComponentInChildren<TextMeshProUGUI>();
            t.text = label;
            t.fontSize = 32;
            t.fontStyle = FontStyles.Bold;
            t.color = primary ? Palette.InkOnAccent : Palette.Ink;
            return (RectTransform)go.transform;
        }

        static TMP_InputField Input(Transform parent, string name, string placeholder, Vector2 pos)
        {
            var go = TMP_DefaultControls.CreateInputField(UiResources);
            go.name = name;
            go.transform.SetParent(parent, false);
            Place(go.transform, 0.5f, 1f, pos, new Vector2(600, 76));
            var field = go.GetComponent<TMP_InputField>();
            field.image.color = Palette.Button;
            field.textComponent.fontSize = 32;
            field.textComponent.color = Palette.Ink;
            var ph = (TextMeshProUGUI)field.placeholder;
            ph.text = placeholder;
            ph.fontSize = 32;
            ph.color = Palette.InkMuted;
            field.characterLimit = 24;
            field.caretColor = Palette.Accent;
            return field;
        }
    }
}
