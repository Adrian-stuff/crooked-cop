// Builds Assets/_Project/Scenes/Main.unity from scratch: post-processing, the Cinemachine board
// camera, the board, sound, and the uGUI screens, in the colours of the art bible (Palette.cs) and
// with the web client's art (Assets/_Project/Art, Resources/Board).
// Run it from the menu (Crooked Cop > Rebuild Main Scene) or `CrookedCop.EditorTools.SceneBuilder.Build()`.
// Rebuilding replaces the scene, so make scene changes here rather than by hand.
using CrookedCop.Audio;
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

            var profile = BuildVolumeProfile();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // The board is flat art and needs no lights; the ambient colour only matters for strays.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.white;
            RenderSettings.fog = false;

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
            camData.renderShadows = false;
            camGo.AddComponent<CinemachineBrain>();

            var focus = new GameObject("BoardFocus").transform;

            var vcam = new GameObject("BoardCam").AddComponent<CinemachineCamera>();
            vcam.Follow = focus;
            vcam.LookAt = focus;
            vcam.Lens.FieldOfView = 35f;
            vcam.Lens.NearClipPlane = 0.1f;
            vcam.Lens.FarClipPlane = 80f;
            var orbit = vcam.gameObject.AddComponent<CinemachineOrbitalFollow>();
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            // Almost straight down, like the web's flat map, with just enough tilt to feel like a table.
            orbit.Radius = 19f;
            orbit.HorizontalAxis.Value = 0f;
            orbit.VerticalAxis.Range = new Vector2(-10f, 89f); // the default range stops at 45 degrees
            orbit.VerticalAxis.Value = 78f;
            orbit.TrackerSettings.PositionDamping = new Vector3(0.35f, 0.35f, 0.35f);
            vcam.gameObject.AddComponent<CinemachineRotationComposer>().Damping = new Vector2(0.3f, 0.3f);

            // ---------- Game objects ----------
            new GameObject("GameSession").AddComponent<GameSession>();

            var boardGo = new GameObject("Board");
            var board = boardGo.AddComponent<BoardView>();
            SetRefs(board, ("labelFont", TMP_Settings.defaultFontAsset));
            var input = boardGo.AddComponent<BoardInput>();
            SetRefs(input, ("board", board), ("focus", focus), ("orbit", orbit));

            var game = new GameObject("Game").AddComponent<GameController>();
            SetRefs(game, ("board", board), ("input", input));

            var sound = new GameObject("Sound").AddComponent<SoundDirector>();
            SetRefs(sound, ("game", game));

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

        // ---------- Post-processing ----------

        static VolumeProfile BuildVolumeProfile()
        {
            var path = $"{Root}/Settings/BoardVolume.asset";
            System.IO.Directory.CreateDirectory($"{Root}/Settings");
            var old = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (old != null) AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            // Light touch: the web art already carries its own glow, so no tonemapping or colour
            // grading (they would shift its colours); a soft bloom on the brightest whites and the
            // web board's dark vignette.
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.25f);
            bloom.threshold.Override(1.0f);
            bloom.scatter.Override(0.6f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.25f);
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

        static Sprite ArtSprite(string file) =>
            AssetDatabase.LoadAssetAtPath<Sprite>($"{Root}/Art/{file}.png") ?? throw new System.Exception($"Missing {Root}/Art/{file}.png");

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
            var homeCard = Card(home, "Card", new Vector2(720, 800));
            var logo = Img(homeCard, "Logo", ArtSprite("brand/logo-crooked-cop"));
            Place(logo, 0.5f, 1f, new Vector2(0, -160), new Vector2(250, 250));
            var sub = Text(homeCard, "Subtitle", "He swore to protect. He chose to betray.", 26, Palette.Accent);
            sub.fontStyle = FontStyles.Italic;
            Place(sub, 0.5f, 1f, new Vector2(0, -318), new Vector2(660, 40));
            var nameIn = Input(homeCard, "NameInput", "Your name", new Vector2(0, -400));
            var codeIn = Input(homeCard, "CodeInput", "Room code (to join)", new Vector2(0, -495));
            var create = Button(homeCard, "CreateButton", "Create room", true);
            Place(create, 0.5f, 0f, new Vector2(-150, 90), new Vector2(280, 88));
            var join = Button(homeCard, "JoinButton", "Join room", false);
            Place(join, 0.5f, 0f, new Vector2(150, 90), new Vector2(280, 88));

            // Lobby
            var lobby = Panel(root, "LobbyPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.35f));
            var lobbyCard = Card(lobby, "Card", new Vector2(780, 760));
            ((RectTransform)lobbyCard).anchoredPosition = new Vector2(-180, 0);
            var roomLabel = Text(lobbyCard, "RoomLabel", "ROOM CODE", 24, Palette.InkMuted, FontStyles.Bold);
            Place(roomLabel, 0.5f, 1f, new Vector2(0, -60), new Vector2(700, 36));
            var code = Text(lobbyCard, "Code", "ABCD", 110, Palette.Accent, FontStyles.Bold);
            code.characterSpacing = 30;
            Place(code, 0.5f, 1f, new Vector2(0, -150), new Vector2(700, 130));
            var players = Text(lobbyCard, "Players", "", 32, Palette.Ink);
            players.alignment = TextAlignmentOptions.TopLeft;
            Place(players, 0.5f, 1f, new Vector2(0, -400), new Vector2(620, 320));
            var hint = Text(lobbyCard, "Hint", "", 24, Palette.InkMuted);
            Place(hint, 0.5f, 0f, new Vector2(0, 190), new Vector2(700, 90));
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

            // Right column: envelopes above, chat (built below, shared with the lobby) underneath.
            var envPanel = Panel(hud, "EnvelopesPanel", new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero, Palette.Panel);
            Place(envPanel, 1f, 1f, new Vector2(-32, -190), new Vector2(512, 330), new Vector2(1, 1));
            var envHead = Text(envPanel, "Heading", "YOUR ENVELOPES", 22, Palette.InkMuted, FontStyles.Bold);
            envHead.alignment = TextAlignmentOptions.Left;
            Place(envHead, 0f, 1f, new Vector2(24, -28), new Vector2(460, 32), new Vector2(0, 0.5f));
            var envelopes = Text(envPanel, "Envelopes", "", 21, Palette.InkSoft);
            envelopes.alignment = TextAlignmentOptions.TopLeft;
            envelopes.overflowMode = TextOverflowModes.Ellipsis;
            Place(envelopes, 0.5f, 0.5f, new Vector2(0, -20), new Vector2(464, 270));

            var logPanel = Panel(hud, "LogPanel", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Palette.Panel);
            Place(logPanel, 0f, 0f, new Vector2(32, 250), new Vector2(540, 290), new Vector2(0, 0));
            var logHead = Text(logPanel, "Heading", "DISPATCH LOG", 22, Palette.InkMuted, FontStyles.Bold);
            logHead.alignment = TextAlignmentOptions.Left;
            Place(logHead, 0f, 1f, new Vector2(24, -28), new Vector2(490, 32), new Vector2(0, 0.5f));
            var log = Text(logPanel, "Log", "", 20, Palette.InkSoft);
            log.alignment = TextAlignmentOptions.BottomLeft;
            log.overflowMode = TextOverflowModes.Truncate;
            Place(log, 0.5f, 0.5f, new Vector2(0, -18), new Vector2(492, 232));

            // The turn line sits on its own pill, so it stays readable over any part of the board.
            var turnPill = Panel(hud, "TurnPill", new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, Vector2.zero, Palette.Panel);
            Place(turnPill, 0.5f, 0f, new Vector2(-150, 200), new Vector2(1000, 60));
            var turn = Text(turnPill, "Turn", "", 28, Palette.Ink, FontStyles.Bold);
            Place(turn, 0.5f, 0.5f, Vector2.zero, new Vector2(960, 54));

            // Action bar: Move and the finish button as buttons, Express / Search / Arrest as the
            // web's action cards.
            var bar = new GameObject("ActionBar", typeof(RectTransform)).GetComponent<RectTransform>();
            bar.SetParent(hud, false);
            Place(bar, 0.5f, 0f, new Vector2(-150, 90), new Vector2(1100, 130));
            var layout = bar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            layout.spacing = 16;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            UnityEngine.UI.Button BarButton(string n, string label, bool primary)
            {
                var b = Button(bar, n, label, primary);
                b.sizeDelta = new Vector2(190, 92);
                return b.GetComponent<UnityEngine.UI.Button>();
            }
            UnityEngine.UI.Button CardButton(string n, string card, string label)
            {
                var b = Button(bar, n, label, false);
                b.sizeDelta = new Vector2(190, 122);
                var btn = b.GetComponent<UnityEngine.UI.Button>();
                btn.image.sprite = ArtSprite("cards/" + card);
                btn.image.type = UnityEngine.UI.Image.Type.Simple;
                btn.image.preserveAspect = true;
                btn.image.color = Color.white;
                btn.GetComponentInChildren<TextMeshProUGUI>().gameObject.SetActive(false); // the card has its title
                var frame = b.gameObject.AddComponent<UnityEngine.UI.Outline>();
                frame.effectColor = Palette.Accent;
                frame.effectDistance = new Vector2(5, -5);
                frame.enabled = false;
                return btn;
            }
            var move = BarButton("MoveButton", "Move", false);
            var express = CardButton("ExpressButton", "card-express", "Express");
            var search = CardButton("SearchButton", "card-search", "Search");
            var arrest = CardButton("ArrestButton", "card-arrest", "Arrest");
            var finish = BarButton("FinishButton", "End turn", true);

            // Camera controls, on the left above the log.
            var zoomIn = Button(hud, "ZoomIn", "+", false);
            Place(zoomIn, 0f, 0f, new Vector2(32, 750), new Vector2(80, 70), new Vector2(0, 0));
            var zoomOut = Button(hud, "ZoomOut", "−", false);
            Place(zoomOut, 0f, 0f, new Vector2(32, 670), new Vector2(80, 70), new Vector2(0, 0));
            var center = Button(hud, "Recenter", "Me", false);
            Place(center, 0f, 0f, new Vector2(32, 590), new Vector2(80, 70), new Vector2(0, 0));
            center.GetComponentInChildren<TextMeshProUGUI>().fontSize = 26;

            // End
            var end = Panel(hud, "EndPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.55f));
            var endCard = Card(end, "Card", new Vector2(800, 520));
            ((RectTransform)endCard).anchoredPosition = new Vector2(-180, 0);
            var endTitle = Text(endCard, "Title", "", 64, Palette.Accent, FontStyles.Bold);
            Place(endTitle, 0.5f, 1f, new Vector2(0, -90), new Vector2(760, 90));
            var endReason = Text(endCard, "Reason", "", 30, Palette.Ink);
            Place(endReason, 0.5f, 0.5f, new Vector2(0, 10), new Vector2(720, 200));
            var rematch = Button(endCard, "RematchButton", "Play again", true);
            Place(rematch, 0.5f, 0f, new Vector2(-150, 80), new Vector2(280, 88));
            var endLeave = Button(endCard, "LeaveButton", "Leave", false);
            Place(endLeave, 0.5f, 0f, new Vector2(150, 80), new Vector2(280, 88));

            // Chat: the right column, in the lobby and during and after the game.
            var chatPanel = BuildChat(root, game);

            // Sound toggles, top right on every screen.
            var musicBtn = Button(root, "MusicButton", "♪ On", false);
            Place(musicBtn, 1f, 1f, new Vector2(-220, -50), new Vector2(130, 64), new Vector2(1, 0.5f));
            musicBtn.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
            var fxBtn = Button(root, "EffectsButton", "FX On", false);
            Place(fxBtn, 1f, 1f, new Vector2(-360, -50), new Vector2(130, 64), new Vector2(1, 0.5f));
            fxBtn.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;

            // Role card, shown when roles are dealt (Panels.tsx RoleReveal).
            var roleCard = Panel(root, "RoleCard", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.6f));
            var rc = Card(roleCard, "Card", new Vector2(700, 800));
            var roleImg = Img(rc, "Art", ArtSprite("roles/role-cop-01"));
            roleImg.preserveAspect = true;
            Place(roleImg, 0.5f, 1f, new Vector2(0, -230), new Vector2(620, 398));
            var roleTitle = Text(rc, "Title", "", 46, Palette.Accent, FontStyles.Bold);
            Place(roleTitle, 0.5f, 1f, new Vector2(0, -475), new Vector2(640, 60));
            var roleBody = Text(rc, "Body", "", 26, Palette.InkSoft);
            Place(roleBody, 0.5f, 1f, new Vector2(0, -590), new Vector2(620, 160));
            var roleOk = Button(rc, "OkButton", "Got it", true);
            Place(roleOk, 0.5f, 0f, new Vector2(0, 60), new Vector2(260, 80));
            roleCard.gameObject.SetActive(false);

            // Toast (above everything)
            var toast = Panel(root, "Toast", new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, Vector2.zero, Palette.PanelSolid);
            Place(toast, 0.5f, 0f, new Vector2(-150, 280), new Vector2(1000, 70));
            var toastText = Text(toast, "Text", "", 28, Palette.Ink);
            Place(toastText, 0.5f, 0.5f, Vector2.zero, new Vector2(960, 64));
            toast.gameObject.SetActive(false);

            SetRefs(ui, ("game", game), ("boardInput", input),
                ("homePanel", home.gameObject), ("lobbyPanel", lobby.gameObject), ("hudPanel", hud.gameObject), ("endPanel", end.gameObject),
                ("chatPanel", chatPanel.gameObject),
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
                ("musicButton", musicBtn.GetComponent<UnityEngine.UI.Button>()), ("effectsButton", fxBtn.GetComponent<UnityEngine.UI.Button>()),
                ("roleCard", roleCard.gameObject), ("roleImage", roleImg), ("roleTitle", roleTitle), ("roleBody", roleBody),
                ("roleOkButton", roleOk.GetComponent<UnityEngine.UI.Button>()),
                ("heisterArt", ArtSprite("roles/role-heister-01")), ("traitorArt", ArtSprite("roles/role-crooked-01")), ("policeArt", ArtSprite("roles/role-cop-01")),
                ("toastText", toastText));
        }

        // The chat panel: a row of channel tabs and a DM picker, the scrolling message list, and a message box.
        static RectTransform BuildChat(Transform root, GameController game)
        {
            var panel = Panel(root, "ChatPanel", new Vector2(1, 0), new Vector2(1, 0), Vector2.zero, Vector2.zero, Palette.Panel);
            Place(panel, 1f, 0f, new Vector2(-32, 250), new Vector2(512, 330), new Vector2(1, 0));
            var chat = panel.gameObject.AddComponent<ChatUI>();

            var tabs = new GameObject("Tabs", typeof(RectTransform)).GetComponent<RectTransform>();
            tabs.SetParent(panel, false);
            Place(tabs, 0.5f, 1f, new Vector2(0, -30), new Vector2(480, 44));
            var row = tabs.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            row.spacing = 6;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = false;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var tab = Button(tabs, "TabTemplate", "All", false);
            tab.sizeDelta = new Vector2(108, 40);
            var tabText = tab.GetComponentInChildren<TextMeshProUGUI>();
            tabText.fontSize = 20;
            tabText.textWrappingMode = TextWrappingModes.NoWrap;

            var dropGo = TMP_DefaultControls.CreateDropdown(UiResources);
            dropGo.name = "DmPicker";
            dropGo.transform.SetParent(tabs, false);
            ((RectTransform)dropGo.transform).sizeDelta = new Vector2(100, 40);
            var drop = dropGo.GetComponent<TMP_Dropdown>();
            drop.image.color = Palette.Button;
            drop.captionText.fontSize = 20;
            drop.captionText.color = Palette.Ink;
            drop.itemText.fontSize = 22;
            drop.template.GetComponent<UnityEngine.UI.Image>().color = Palette.PanelSolid;
            drop.itemText.color = Palette.Ink;
            drop.template.sizeDelta = new Vector2(240, drop.template.sizeDelta.y);

            // Message list: a ScrollRect over one growing text block.
            var view = new GameObject("List", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D)).GetComponent<RectTransform>();
            view.SetParent(panel, false);
            Place(view, 0.5f, 0.5f, new Vector2(0, 12), new Vector2(472, 186));
            var content = Text(view, "Messages", "", 21, Palette.InkSoft);
            content.alignment = TextAlignmentOptions.BottomLeft;
            var crt = (RectTransform)content.transform;
            crt.anchorMin = new Vector2(0, 0); crt.anchorMax = new Vector2(1, 0);
            crt.pivot = new Vector2(0.5f, 0f);
            crt.offsetMin = crt.offsetMax = Vector2.zero;
            var fit = content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            fit.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            var scroll = view.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            scroll.content = crt;
            scroll.horizontal = false;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            view.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color(0, 0, 0, 0.001f); // catches scroll and drag

            var input = Input(panel, "MessageInput", "Message everyone…", Vector2.zero);
            Place(input, 0f, 0f, new Vector2(20, 18), new Vector2(360, 56), new Vector2(0, 0));
            input.textComponent.fontSize = 22;
            ((TextMeshProUGUI)input.placeholder).fontSize = 22;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 500;
            var send = Button(panel, "SendButton", "Send", true);
            Place(send, 1f, 0f, new Vector2(-20, 18), new Vector2(104, 56), new Vector2(1, 0));
            send.GetComponentInChildren<TextMeshProUGUI>().fontSize = 24;
            var muted = Text(panel, "Muted", "", 20, Palette.InkMuted);
            Place(muted, 0.5f, 0f, new Vector2(0, 46), new Vector2(470, 56));

            SetRefs(chat, ("game", game), ("tabRow", tabs), ("tabTemplate", tab.GetComponent<UnityEngine.UI.Button>()),
                ("dmPicker", drop), ("scroll", scroll), ("list", content), ("input", input),
                ("sendButton", send.GetComponent<UnityEngine.UI.Button>()), ("mutedNote", muted));
            return panel;
        }

        static UnityEngine.UI.Image Img(Transform parent, string name, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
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
