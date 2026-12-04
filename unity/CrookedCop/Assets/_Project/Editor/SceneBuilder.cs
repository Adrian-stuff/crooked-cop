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
            orbit.VerticalAxis.Value = CrookedCop.Board.BoardInput.DefaultAngle;
            orbit.TrackerSettings.PositionDamping = Vector3.zero; // BoardInput does all the smoothing
            vcam.gameObject.AddComponent<CinemachineRotationComposer>().Damping = Vector2.zero;

            // ---------- Game objects ----------
            new GameObject("GameSession").AddComponent<GameSession>();

            var boardGo = new GameObject("Board");
            var board = boardGo.AddComponent<BoardView>();
            SetRefs(board, ("labelFont", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiKit.DisplayFont)));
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

        // Fonts and panel shapes from Crooked Cop > Build UI Kit (UiKit.cs).
        static TMP_FontAsset displayFont, textFont;
        static Sprite round, roundLine, shadow;

        enum Kind { Primary, Normal, Ghost }

        // Screen layout, in reference pixels (1920 x 1080): a top bar, a left column (players, log),
        // a right column (envelopes, chat), and the board in between with the action dock under it.
        const float TopH = 96f, Gap = 20f, LeftW = 380f, RightW = 460f;
        const float BoardMidX = (LeftW - RightW) / 2f; // centre of the board area, from screen centre

        static void BuildUi(GameController game, BoardInput input)
        {
            displayFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiKit.DisplayFont) ?? throw new System.Exception("Run Crooked Cop > Build UI Kit first.");
            textFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiKit.TextFont);
            round = ArtSprite("ui/round");
            roundLine = ArtSprite("ui/round-line");
            shadow = ArtSprite("ui/shadow");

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

            // ---------- Home ----------
            var home = Panel(root, "HomePanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.03f, 0.55f));
            var homeCard = Card(home, "Card", new Vector2(640, 740));
            var logo = Img(homeCard, "Logo", ArtSprite("brand/logo-crooked-cop"));
            Place(logo, 0.5f, 1f, new Vector2(0, -150), new Vector2(230, 230));
            var sub = Text(homeCard, "Tagline", "He swore to protect. He chose to betray.", 24, Palette.Accent, FontStyles.Italic);
            Place(sub, 0.5f, 1f, new Vector2(0, -298), new Vector2(580, 36));
            FieldLabel(homeCard, "NameLabel", "YOUR NAME", new Vector2(-280, -350));
            var nameIn = Input(homeCard, "NameInput", "What should we call you?");
            Place(nameIn, 0.5f, 1f, new Vector2(0, -405), new Vector2(560, 68));
            var create = Button(homeCard, "CreateButton", "Create a room", Kind.Primary);
            Place(create, 0.5f, 1f, new Vector2(0, -505), new Vector2(560, 76));
            var or = Text(homeCard, "Or", "or join a room with its code", 20, Palette.InkMuted);
            Place(or, 0.5f, 1f, new Vector2(0, -582), new Vector2(560, 30));
            var codeIn = Input(homeCard, "CodeInput", "ABCD");
            Place(codeIn, 0.5f, 1f, new Vector2(-110, -650), new Vector2(340, 72));
            codeIn.textComponent.alignment = TextAlignmentOptions.Center;
            codeIn.textComponent.characterSpacing = 40;
            codeIn.textComponent.font = displayFont;
            codeIn.textComponent.fontSize = 40;
            ((TextMeshProUGUI)codeIn.placeholder).alignment = TextAlignmentOptions.Center;
            ((TextMeshProUGUI)codeIn.placeholder).characterSpacing = 40;
            ((TextMeshProUGUI)codeIn.placeholder).font = displayFont;
            ((TextMeshProUGUI)codeIn.placeholder).fontSize = 40;
            var join = Button(homeCard, "JoinButton", "Join", Kind.Normal);
            Place(join, 0.5f, 1f, new Vector2(180, -650), new Vector2(200, 72));

            // ---------- Lobby ----------
            var lobby = Panel(root, "LobbyPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.03f, 0.55f));
            var lobbyCard = Card(lobby, "Card", new Vector2(760, 780));
            ((RectTransform)lobbyCard).anchoredPosition = new Vector2(-(RightW + Gap) / 2f, 0);
            var roomLabel = Text(lobbyCard, "RoomLabel", "ROOM CODE", 20, Palette.InkMuted, FontStyles.Bold);
            roomLabel.characterSpacing = 12;
            Place(roomLabel, 0.5f, 1f, new Vector2(0, -56), new Vector2(700, 30));
            var code = Display(lobbyCard, "Code", "ABCD", 120, Palette.Accent);
            code.characterSpacing = 28;
            Place(code, 0.5f, 1f, new Vector2(0, -140), new Vector2(700, 130));
            var shareHint = Text(lobbyCard, "Share", "Share this code with your friends.", 20, Palette.InkMuted);
            Place(shareHint, 0.5f, 1f, new Vector2(0, -222), new Vector2(700, 30));
            var playersBox = Box(lobbyCard, "PlayersBox", Palette.Bar);
            Place(playersBox, 0.5f, 1f, new Vector2(0, -400), new Vector2(660, 300));
            var players = Text(playersBox, "Players", "", 28, Palette.Ink);
            players.alignment = TextAlignmentOptions.TopLeft;
            players.lineSpacing = 18;
            Stretch(players, 28, 22);
            var hint = Text(lobbyCard, "Hint", "", 22, Palette.InkMuted);
            Place(hint, 0.5f, 0f, new Vector2(0, 168), new Vector2(680, 80));
            var start = Button(lobbyCard, "StartButton", "Start game", Kind.Primary);
            Place(start, 0.5f, 0f, new Vector2(-140, 74), new Vector2(260, 76));
            var lobbyLeave = Button(lobbyCard, "LeaveButton", "Leave", Kind.Ghost);
            Place(lobbyLeave, 0.5f, 0f, new Vector2(140, 74), new Vector2(260, 76));

            // ---------- HUD ----------
            var hud = Panel(root, "HudPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0));
            hud.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;

            // Top bar: round and phase on the left with your goal under them, the clock in the middle.
            var top = Panel(hud, "TopBar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -TopH), Vector2.zero, Palette.Bar);
            var topLine = Panel(top, "Line", new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 2), Palette.Line);
            topLine.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            var miniLogo = Img(top, "Logo", ArtSprite("brand/logo-crooked-cop-128"));
            Place(miniLogo, 0f, 0.5f, new Vector2(Gap + 32, 0), new Vector2(64, 64));
            var roundText = Display(top, "Round", "ROUND 1 / 15", 26, Palette.Accent);
            roundText.alignment = TextAlignmentOptions.Left;
            roundText.textWrappingMode = TextWrappingModes.NoWrap;
            Place(roundText, 0f, 1f, new Vector2(Gap + 82, -30), new Vector2(220, 36), new Vector2(0, 0.5f));
            var phaseChip = Box(top, "PhaseChip", Palette.BandSetup, false);
            Place(phaseChip, 0f, 1f, new Vector2(Gap + 290, -30), new Vector2(240, 34), new Vector2(0, 0.5f));
            var phase = Text(phaseChip, "Phase", "SETUP", 17, Color.white, FontStyles.Bold);
            phase.characterSpacing = 8;
            Stretch(phase, 10, 0);
            var goal = Text(top, "Goal", "", 19, Palette.InkMuted);
            goal.alignment = TextAlignmentOptions.Left;
            goal.textWrappingMode = TextWrappingModes.NoWrap;
            goal.overflowMode = TextOverflowModes.Ellipsis;
            Place(goal, 0f, 1f, new Vector2(Gap + 82, -68), new Vector2(720, 30), new Vector2(0, 0.5f));
            var timer = Display(top, "Timer", "0:45", 56, Palette.Ink);
            Place(timer, 0.5f, 0.5f, new Vector2(BoardMidX, 0), new Vector2(240, 80));
            var leave = Button(top, "LeaveButton", "Leave", Kind.Ghost);
            Place(leave, 1f, 0.5f, new Vector2(-Gap, 0), new Vector2(120, 52), new Vector2(1, 0.5f));
            SmallText(leave, 20);

            // Left column: who's playing, then what's happened.
            var playersPanel = Box(hud, "PlayersPanel", Palette.Panel);
            Place(playersPanel, 0f, 1f, new Vector2(Gap, -TopH - Gap), new Vector2(LeftW, 380), new Vector2(0, 1));
            Heading(playersPanel, "PLAYERS");
            var roster = Text(playersPanel, "Roster", "", 20, Palette.InkSoft);
            roster.alignment = TextAlignmentOptions.TopLeft;
            roster.overflowMode = TextOverflowModes.Ellipsis;
            roster.lineSpacing = -6;
            Stretch(roster, 20, 14, 52);

            var logPanel = Box(hud, "LogPanel", Palette.Panel);
            var lrt = (RectTransform)logPanel.transform;
            lrt.anchorMin = new Vector2(0, 0); lrt.anchorMax = new Vector2(0, 1);
            lrt.offsetMin = new Vector2(Gap, Gap);
            lrt.offsetMax = new Vector2(Gap + LeftW, -TopH - Gap - 380 - 16);
            Heading(logPanel, "DISPATCH LOG");
            var log = Text(logPanel, "Log", "", 18, Palette.InkSoft);
            log.alignment = TextAlignmentOptions.BottomLeft;
            log.overflowMode = TextOverflowModes.Truncate;
            log.lineSpacing = -4;
            log.paragraphSpacing = 8;
            Stretch(log, 20, 14, 52);

            // Right column: your envelopes; the chat (built below, shared with the lobby) sits under them.
            const float envH = 360f;
            var envPanel = Box(hud, "EnvelopesPanel", Palette.Panel);
            Place(envPanel, 1f, 1f, new Vector2(-Gap, -TopH - Gap), new Vector2(RightW, envH), new Vector2(1, 1));
            Heading(envPanel, "YOUR ENVELOPES");
            var envelopes = Text(envPanel, "Envelopes", "", 19, Palette.InkSoft);
            envelopes.alignment = TextAlignmentOptions.TopLeft;
            envelopes.overflowMode = TextOverflowModes.Ellipsis;
            envelopes.lineSpacing = -4;
            Stretch(envelopes, 20, 14, 52);

            // Over the board: the hovered station's name, and the camera buttons at its top right.
            var hoverBox = Box(hud, "Hover", Palette.Bar);
            Place(hoverBox, 0.5f, 1f, new Vector2(BoardMidX, -TopH - Gap - 24), new Vector2(380, 48));
            var hover = Display(hoverBox, "Text", "", 26, Palette.Accent);
            Stretch(hover, 12, 0);

            var camCol = new GameObject("CameraButtons", typeof(RectTransform)).GetComponent<RectTransform>();
            camCol.SetParent(hud, false);
            Place(camCol, 1f, 1f, new Vector2(-RightW - Gap * 2, -TopH - Gap), new Vector2(64, 3 * 64 + 2 * 8), new Vector2(1, 1));
            var camLayout = camCol.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            camLayout.spacing = 8;
            camLayout.childControlWidth = camLayout.childControlHeight = false;
            camLayout.childForceExpandWidth = camLayout.childForceExpandHeight = false;
            RectTransform CamButton(string n, string label, float size)
            {
                var b = Button(camCol, n, label, Kind.Normal);
                b.sizeDelta = new Vector2(64, 64);
                SmallText(b, size);
                return b;
            }
            var zoomIn = CamButton("ZoomIn", "+", 36);
            var zoomOut = CamButton("ZoomOut", "−", 36);
            var center = CamButton("Recenter", "Me", 20);

            // Action dock under the board (ActionDock.tsx): what to do now on top, the actions below.
            var dock = Card(hud, "Dock", new Vector2(1000, 186));
            Place(dock, 0.5f, 0f, new Vector2(BoardMidX, Gap), new Vector2(1000, 186), new Vector2(0.5f, 0f));
            var turn = Display(dock, "Turn", "", 28, Palette.Ink);
            turn.textWrappingMode = TextWrappingModes.NoWrap;
            turn.overflowMode = TextOverflowModes.Ellipsis;
            Place(turn, 0.5f, 1f, new Vector2(0, -32), new Vector2(940, 40));
            var bar = new GameObject("Actions", typeof(RectTransform)).GetComponent<RectTransform>();
            bar.SetParent(dock, false);
            Place(bar, 0.5f, 0f, new Vector2(0, 16), new Vector2(960, 112), new Vector2(0.5f, 0f));
            var layout = bar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            layout.spacing = 14;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            UnityEngine.UI.Button BarButton(string n, string label, Kind kind)
            {
                var b = Button(bar, n, label, kind);
                b.sizeDelta = new Vector2(170, 72);
                SmallText(b, 26);
                return b.GetComponent<UnityEngine.UI.Button>();
            }
            UnityEngine.UI.Button CardButton(string n, string card)
            {
                var b = Button(bar, n, "", Kind.Normal);
                b.sizeDelta = new Vector2(168, 108);
                var btn = b.GetComponent<UnityEngine.UI.Button>();
                btn.image.sprite = ArtSprite("cards/" + card);
                btn.image.type = UnityEngine.UI.Image.Type.Simple;
                btn.image.preserveAspect = true;
                btn.image.color = Color.white;
                Object.DestroyImmediate(b.Find("Line")?.gameObject);
                btn.GetComponentInChildren<TextMeshProUGUI>().gameObject.SetActive(false); // the card has its title
                var frame = b.gameObject.AddComponent<UnityEngine.UI.Outline>();
                frame.effectColor = Palette.Accent;
                frame.effectDistance = new Vector2(4, -4);
                frame.enabled = false;
                return btn;
            }
            var move = BarButton("MoveButton", "Move", Kind.Normal);
            var express = CardButton("ExpressButton", "card-express");
            var search = CardButton("SearchButton", "card-search");
            var arrest = CardButton("ArrestButton", "card-arrest");
            var finish = BarButton("FinishButton", "End turn", Kind.Primary);

            // ---------- End ----------
            var end = Panel(hud, "EndPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.03f, 0.6f));
            var endCard = Card(end, "Card", new Vector2(760, 520));
            ((RectTransform)endCard).anchoredPosition = new Vector2(BoardMidX, 0);
            var endBand = Box(endCard, "Band", Palette.BandPolice, false);
            Place(endBand, 0.5f, 1f, new Vector2(0, -8), new Vector2(744, 150), new Vector2(0.5f, 1f));
            var endKicker = Text(endBand, "Kicker", "FINAL VERDICT", 18, new Color(1, 1, 1, 0.85f), FontStyles.Bold);
            endKicker.characterSpacing = 25;
            Place(endKicker, 0.5f, 1f, new Vector2(0, -32), new Vector2(700, 30));
            var endTitle = Display(endBand, "Title", "", 64, Palette.Ink);
            Place(endTitle, 0.5f, 0f, new Vector2(0, 50), new Vector2(720, 80));
            var endReason = Text(endCard, "Reason", "", 26, Palette.InkSoft);
            Place(endReason, 0.5f, 0.5f, new Vector2(0, -10), new Vector2(680, 170));
            var rematch = Button(endCard, "RematchButton", "Play again", Kind.Primary);
            Place(rematch, 0.5f, 0f, new Vector2(-140, 60), new Vector2(260, 76));
            var endLeave = Button(endCard, "LeaveButton", "Leave", Kind.Ghost);
            Place(endLeave, 0.5f, 0f, new Vector2(140, 60), new Vector2(260, 76));

            // ---------- Chat ----------
            var chatPanel = BuildChat(root, game, TopH + Gap + envH + 16f);

            // Sound toggles, top right on every screen (beside Leave in the game).
            var settingsBtn = Button(root, "SettingsButton", "Settings", Kind.Ghost);
            Place(settingsBtn, 1f, 1f, new Vector2(-Gap - 120 - 12, -TopH / 2f), new Vector2(150, 52), new Vector2(1, 0.5f));
            SmallText(settingsBtn, 20);

            // ---------- Phase banner (Panels.tsx PhaseBanner) ----------
            var banner = new GameObject("PhaseBanner", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            banner.SetParent(root, false);
            banner.anchorMin = new Vector2(0, 0.5f); banner.anchorMax = new Vector2(1, 0.5f);
            banner.sizeDelta = new Vector2(0, 230);
            banner.GetComponent<CanvasGroup>().blocksRaycasts = false;
            var band = banner.gameObject.AddComponent<UnityEngine.UI.Image>();
            band.color = Palette.BandPolice;
            band.raycastTarget = false;
            var bandEdgeTop = Panel(banner, "EdgeTop", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -4), Vector2.zero, new Color(0, 0, 0, 0.35f));
            var bandEdgeBottom = Panel(banner, "EdgeBottom", new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 4), new Color(0, 0, 0, 0.35f));
            bandEdgeTop.GetComponent<UnityEngine.UI.Image>().raycastTarget = bandEdgeBottom.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            var bKicker = Text(banner, "Kicker", "ROUND 1 OF 15", 20, new Color(1, 1, 1, 0.85f), FontStyles.Bold);
            bKicker.characterSpacing = 25;
            Place(bKicker, 0.5f, 0.5f, new Vector2(0, 70), new Vector2(1400, 30));
            var bTitle = Display(banner, "Title", "Police Phase", 96, Palette.Ink);
            Place(bTitle, 0.5f, 0.5f, new Vector2(0, 2), new Vector2(1600, 110));
            var bSub = Text(banner, "Sub", "", 24, Palette.Accent, FontStyles.Bold);
            Place(bSub, 0.5f, 0.5f, new Vector2(0, -74), new Vector2(1400, 34));
            banner.gameObject.SetActive(false);

            // ---------- Role card (Panels.tsx RoleReveal) ----------
            var roleCard = Panel(root, "RoleCard", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.03f, 0.7f));
            var rc = Card(roleCard, "Card", new Vector2(680, 820));
            var roleImg = Img(rc, "Art", ArtSprite("roles/role-cop-01"));
            Place(roleImg, 0.5f, 1f, new Vector2(0, -224), new Vector2(620, 400));
            var roleKicker = Text(rc, "Kicker", "YOUR ROLE", 18, Palette.InkMuted, FontStyles.Bold);
            roleKicker.characterSpacing = 25;
            Place(roleKicker, 0.5f, 1f, new Vector2(0, -452), new Vector2(620, 28));
            var roleTitle = Display(rc, "Title", "", 52, Palette.Accent);
            Place(roleTitle, 0.5f, 1f, new Vector2(0, -500), new Vector2(640, 64));
            var roleBody = Text(rc, "Body", "", 23, Palette.InkSoft);
            Place(roleBody, 0.5f, 1f, new Vector2(0, -610), new Vector2(600, 150));
            var roleOk = Button(rc, "OkButton", "Got it", Kind.Primary);
            Place(roleOk, 0.5f, 0f, new Vector2(0, 48), new Vector2(260, 72));
            roleCard.gameObject.SetActive(false);

            // ---------- Toast (above everything) ----------
            var toast = Box(root, "Toast", Palette.Bar);
            Place(toast, 0.5f, 0f, new Vector2(BoardMidX, Gap + 186 + 16), new Vector2(900, 60), new Vector2(0.5f, 0f));
            toast.Find("Line").GetComponent<UnityEngine.UI.Image>().color = Palette.Accent;
            var toastText = Text(toast, "Text", "", 22, Palette.Ink);
            Stretch(toastText, 20, 6);
            toast.gameObject.SetActive(false);

            // Every text not given the display face uses Inter (including the stock dropdown and inputs).
            foreach (var t in canvasGo.GetComponentsInChildren<TMP_Text>(true))
                if (t.font != displayFont) t.font = textFont;

            BuildSettings(root, input, settingsBtn);

            // ---------- Jump scare flash (dev dashboard), above everything ----------
            var scareFlash = Panel(root, "ScareFlash", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.black);
            scareFlash.gameObject.AddComponent<ScareFlash>();
            scareFlash.SetAsLastSibling();

            SetRefs(ui, ("game", game), ("boardInput", input),
                ("homePanel", home.gameObject), ("lobbyPanel", lobby.gameObject), ("hudPanel", hud.gameObject), ("endPanel", end.gameObject),
                ("chatPanel", chatPanel.gameObject),
                ("nameInput", nameIn), ("codeInput", codeIn),
                ("createButton", create.GetComponent<UnityEngine.UI.Button>()), ("joinButton", join.GetComponent<UnityEngine.UI.Button>()),
                ("lobbyCode", code), ("lobbyPlayers", players), ("lobbyHint", hint),
                ("startButton", start.GetComponent<UnityEngine.UI.Button>()), ("lobbyLeaveButton", lobbyLeave.GetComponent<UnityEngine.UI.Button>()),
                ("roundText", roundText), ("phaseText", phase), ("phaseChip", phaseChip.GetComponent<UnityEngine.UI.Image>()),
                ("timerText", timer), ("goalText", goal), ("turnText", turn), ("rosterText", roster),
                ("envelopesText", envelopes), ("logText", log), ("hoverText", hover),
                ("moveButton", move), ("expressButton", express), ("searchButton", search), ("arrestButton", arrest), ("finishButton", finish),
                ("hudLeaveButton", leave.GetComponent<UnityEngine.UI.Button>()),
                ("zoomInButton", zoomIn.GetComponent<UnityEngine.UI.Button>()), ("zoomOutButton", zoomOut.GetComponent<UnityEngine.UI.Button>()),
                ("recenterButton", center.GetComponent<UnityEngine.UI.Button>()),
                ("endBand", endBand.GetComponent<UnityEngine.UI.Image>()), ("endTitle", endTitle), ("endReason", endReason),
                ("rematchButton", rematch.GetComponent<UnityEngine.UI.Button>()), ("endLeaveButton", endLeave.GetComponent<UnityEngine.UI.Button>()),
                ("banner", banner.GetComponent<CanvasGroup>()), ("bannerBand", band), ("bannerKicker", bKicker), ("bannerTitle", bTitle), ("bannerSub", bSub),
                ("roleCard", roleCard.gameObject), ("roleImage", roleImg), ("roleTitle", roleTitle), ("roleBody", roleBody),
                ("roleOkButton", roleOk.GetComponent<UnityEngine.UI.Button>()),
                ("heisterArt", ArtSprite("roles/role-heister-01")), ("traitorArt", ArtSprite("roles/role-crooked-01")), ("policeArt", ArtSprite("roles/role-cop-01")),
                ("toastText", toastText));
        }

        // The chat panel: a row of channel tabs and a DM picker, the scrolling message list, and a message box.
        // It fills the right column below `topInset`.
        static RectTransform BuildChat(Transform root, GameController game, float topInset)
        {
            var panel = Box(root, "ChatPanel", Palette.Panel);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = new Vector2(1, 0); prt.anchorMax = new Vector2(1, 1);
            prt.pivot = new Vector2(1, 0.5f);
            prt.offsetMin = new Vector2(-Gap - RightW, Gap);
            prt.offsetMax = new Vector2(-Gap, -topInset);
            var chat = panel.gameObject.AddComponent<ChatUI>();

            var tabs = new GameObject("Tabs", typeof(RectTransform)).GetComponent<RectTransform>();
            tabs.SetParent(panel, false);
            tabs.anchorMin = new Vector2(0, 1); tabs.anchorMax = new Vector2(1, 1);
            tabs.pivot = new Vector2(0.5f, 1f);
            tabs.offsetMin = new Vector2(16, -56); tabs.offsetMax = new Vector2(-16, -14);
            var row = tabs.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            row.spacing = 6;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = false;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var tab = Button(tabs, "TabTemplate", "All", Kind.Normal);
            tab.sizeDelta = new Vector2(104, 40);
            var tabText = SmallText(tab, 18);
            tabText.textWrappingMode = TextWrappingModes.NoWrap;
            Object.DestroyImmediate(tab.Find("Line").gameObject);

            var dropGo = TMP_DefaultControls.CreateDropdown(UiResources);
            dropGo.name = "DmPicker";
            dropGo.transform.SetParent(tabs, false);
            ((RectTransform)dropGo.transform).sizeDelta = new Vector2(100, 40);
            var drop = dropGo.GetComponent<TMP_Dropdown>();
            drop.image.sprite = round;
            drop.image.type = UnityEngine.UI.Image.Type.Sliced;
            drop.image.color = Palette.Button;
            drop.captionText.fontSize = 18;
            drop.captionText.color = Palette.Ink;
            drop.itemText.fontSize = 20;
            drop.template.GetComponent<UnityEngine.UI.Image>().color = Palette.PanelSolid;
            drop.itemText.color = Palette.Ink;
            drop.template.sizeDelta = new Vector2(240, drop.template.sizeDelta.y);

            // A hairline under the tabs.
            var rule = Panel(panel, "Rule", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -68), new Vector2(0, -66), Palette.Line);
            rule.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;

            // Message list: a ScrollRect over one growing text block, between the tabs and the input.
            var view = new GameObject("List", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D)).GetComponent<RectTransform>();
            view.SetParent(panel, false);
            view.anchorMin = Vector2.zero; view.anchorMax = Vector2.one;
            view.offsetMin = new Vector2(20, 90); view.offsetMax = new Vector2(-16, -76);
            var content = Text(view, "Messages", "", 19, Palette.InkSoft);
            content.alignment = TextAlignmentOptions.BottomLeft;
            content.lineSpacing = -4;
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

            var input = Input(panel, "MessageInput", "Message everyone…");
            Place(input, 0f, 0f, new Vector2(16, 16), new Vector2(RightW - 32 - 100 - 10, 58), new Vector2(0, 0));
            input.textComponent.fontSize = 20;
            ((TextMeshProUGUI)input.placeholder).fontSize = 20;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 500;
            var send = Button(panel, "SendButton", "Send", Kind.Primary);
            Place(send, 1f, 0f, new Vector2(-16, 16), new Vector2(100, 58), new Vector2(1, 0));
            SmallText(send, 22);
            var muted = Text(panel, "Muted", "", 18, Palette.InkMuted);
            Place(muted, 0.5f, 0f, new Vector2(0, 44), new Vector2(RightW - 40, 56));

            SetRefs(chat, ("game", game), ("tabRow", tabs), ("tabTemplate", tab.GetComponent<UnityEngine.UI.Button>()),
                ("dmPicker", drop), ("scroll", scroll), ("list", content), ("input", input),
                ("sendButton", send.GetComponent<UnityEngine.UI.Button>()), ("mutedNote", muted));
            return (RectTransform)panel.transform;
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

        // A flat, square-cornered fill (full-screen dimmers, bars, hairlines).
        // ---------- Settings window (SettingsPanel) ----------

        const float SetW = 680, RowH = 60;

        static void BuildSettings(Transform root, BoardInput input, RectTransform openButton)
        {
            var dim = Panel(root, "Settings", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.03f, 0.7f));
            var card = Card(dim, "Card", new Vector2(SetW, 800));
            var title = Display(card, "Title", "Settings", 46, Palette.Ink);
            title.alignment = TextAlignmentOptions.Left;
            Place(title, 0f, 1f, new Vector2(36, -56), new Vector2(400, 60), new Vector2(0, 0.5f));

            var y = -112f;
            Section(card, "SOUND", ref y);
            var (volume, volumeValue) = SliderRow(card, "Volume", ref y);
            var music = SwitchRow(card, "Music", ref y);
            var effects = SwitchRow(card, "Sound effects", ref y);
            Section(card, "CAMERA", ref y);
            var follow = SwitchRow(card, "Follow my position", ref y);
            var (angle, angleValue) = SliderRow(card, "Camera angle", ref y);
            var (smooth, smoothValue) = SliderRow(card, "Camera smoothing", ref y);

            // Display: its own group, so phones can hide it whole.
            var display = new GameObject("Display", typeof(RectTransform)).GetComponent<RectTransform>();
            display.SetParent(card, false);
            display.anchorMin = Vector2.zero; display.anchorMax = Vector2.one;
            display.offsetMin = display.offsetMax = Vector2.zero;
            Section(display, "DISPLAY", ref y);
            var fullscreen = SwitchRow(display, "Fullscreen", ref y);

            var reset = Button(card, "ResetButton", "Reset to defaults", Kind.Ghost);
            Place(reset, 0f, 0f, new Vector2(36, 36), new Vector2(260, 64), Vector2.zero);
            SmallText(reset, 22);
            var done = Button(card, "DoneButton", "Done", Kind.Primary);
            Place(done, 1f, 0f, new Vector2(-36, 36), new Vector2(200, 64), new Vector2(1, 0));

            var panel = root.gameObject.AddComponent<SettingsPanel>();
            SetRefs(panel, ("boardInput", input), ("window", dim.gameObject),
                ("openButton", openButton.GetComponent<UnityEngine.UI.Button>()),
                ("closeButton", done.GetComponent<UnityEngine.UI.Button>()), ("resetButton", reset.GetComponent<UnityEngine.UI.Button>()),
                ("volumeSlider", volume), ("volumeValue", volumeValue), ("musicSwitch", music), ("effectsSwitch", effects),
                ("followSwitch", follow), ("angleSlider", angle), ("angleValue", angleValue),
                ("smoothSlider", smooth), ("smoothValue", smoothValue),
                ("displaySection", display.gameObject), ("fullscreenSwitch", fullscreen));
        }

        static void Section(Transform parent, string text, ref float y)
        {
            y -= 10;
            var h = Text(parent, text + "Heading", text, 16, Palette.InkMuted, FontStyles.Bold);
            h.characterSpacing = 14;
            h.alignment = TextAlignmentOptions.Left;
            Place(h, 0f, 1f, new Vector2(36, y - 14), new Vector2(400, 26), new Vector2(0, 0.5f));
            y -= 34;
        }

        static TextMeshProUGUI RowLabel(Transform parent, string text, float y)
        {
            var t = Text(parent, text, text, 24, Palette.InkSoft);
            t.alignment = TextAlignmentOptions.Left;
            Place(t, 0f, 1f, new Vector2(36, y - RowH / 2f), new Vector2(300, RowH), new Vector2(0, 0.5f));
            return t;
        }

        static UnityEngine.UI.Button SwitchRow(Transform parent, string label, ref float y)
        {
            RowLabel(parent, label, y);
            var b = Button(parent, label + " Switch", "On", Kind.Normal);
            Place(b, 1f, 1f, new Vector2(-36, y - RowH / 2f), new Vector2(110, 46), new Vector2(1, 0.5f));
            SmallText(b, 20);
            y -= RowH;
            return b.GetComponent<UnityEngine.UI.Button>();
        }

        static (UnityEngine.UI.Slider, TextMeshProUGUI) SliderRow(Transform parent, string label, ref float y)
        {
            RowLabel(parent, label, y);
            var value = Text(parent, label + " Value", "", 20, Palette.InkMuted, FontStyles.Bold);
            value.alignment = TextAlignmentOptions.Right;
            Place(value, 1f, 1f, new Vector2(-36, y - RowH / 2f), new Vector2(110, RowH), new Vector2(1, 0.5f));

            var rt = new GameObject(label + " Slider", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            Place(rt, 1f, 1f, new Vector2(-36 - 110 - 16, y - RowH / 2f), new Vector2(250, 40), new Vector2(1, 0.5f));
            var track = Img(rt, "Track", round);
            track.preserveAspect = false; track.type = UnityEngine.UI.Image.Type.Sliced; track.pixelsPerUnitMultiplier = 3f;
            track.color = Palette.Bar;
            var trt = (RectTransform)track.transform;
            trt.anchorMin = new Vector2(0, 0.5f); trt.anchorMax = new Vector2(1, 0.5f); trt.sizeDelta = new Vector2(0, 12);

            var fillArea = new GameObject("Fill Area", typeof(RectTransform)).GetComponent<RectTransform>();
            fillArea.SetParent(rt, false);
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f); fillArea.sizeDelta = new Vector2(0, 12);
            var fill = Img(fillArea, "Fill", round);
            fill.preserveAspect = false; fill.type = UnityEngine.UI.Image.Type.Sliced; fill.pixelsPerUnitMultiplier = 3f;
            fill.color = Palette.Accent;
            var frt = (RectTransform)fill.transform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = new Vector2(0, 1); frt.offsetMin = frt.offsetMax = Vector2.zero;

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform)).GetComponent<RectTransform>();
            handleArea.SetParent(rt, false);
            handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one;
            handleArea.offsetMin = new Vector2(14, 0); handleArea.offsetMax = new Vector2(-14, 0);
            var handle = Img(handleArea, "Handle", round);
            handle.preserveAspect = false; handle.type = UnityEngine.UI.Image.Type.Sliced; handle.pixelsPerUnitMultiplier = 1.4f;
            handle.color = Palette.Ink;
            var hrt = (RectTransform)handle.transform;
            hrt.anchorMin = new Vector2(0, 0); hrt.anchorMax = new Vector2(0, 1); hrt.sizeDelta = new Vector2(28, 0);

            // The slider's own hit area: the whole row height, so it's easy to grab on a phone.
            var hit = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            hit.color = new Color(0, 0, 0, 0);
            var slider = rt.gameObject.AddComponent<UnityEngine.UI.Slider>();
            slider.fillRect = frt;
            slider.handleRect = hrt;
            slider.targetGraphic = handle;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            y -= RowH;
            return (slider, value);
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
            go.GetComponent<UnityEngine.UI.Image>().color = color;
            return rt;
        }

        // A rounded panel (the web's .panel): a fill with a 2 px border in --line.
        static RectTransform Box(Transform parent, string name, Color color, bool line = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = round;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            if (line)
            {
                var l = new GameObject("Line", typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<RectTransform>();
                l.SetParent(rt, false);
                l.anchorMin = Vector2.zero; l.anchorMax = Vector2.one;
                l.offsetMin = l.offsetMax = Vector2.zero;
                var li = l.GetComponent<UnityEngine.UI.Image>();
                li.sprite = roundLine;
                li.type = UnityEngine.UI.Image.Type.Sliced;
                li.color = Palette.Line;
                li.raycastTarget = false;
            }
            return rt;
        }

        // A floating card: a rounded panel over a soft shadow. Content goes on the returned root.
        static RectTransform Card(Transform parent, string name, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            var sh = Img(rt, "Shadow", shadow);
            sh.preserveAspect = false;
            sh.type = UnityEngine.UI.Image.Type.Sliced;
            sh.color = new Color(0, 0, 0, 0.6f);
            var srt = (RectTransform)sh.transform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(-36, -48); srt.offsetMax = new Vector2(36, 28);
            var fill = Box(rt, "Fill", Palette.Panel);
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fill.GetComponent<UnityEngine.UI.Image>().raycastTarget = true; // clicks on the card don't reach the board
            return rt;
        }

        static void Heading(Transform panel, string text)
        {
            var h = Text(panel, "Heading", text, 16, Palette.InkMuted, FontStyles.Bold);
            h.characterSpacing = 14;
            h.alignment = TextAlignmentOptions.Left;
            Place(h, 0f, 1f, new Vector2(20, -28), new Vector2(400, 26), new Vector2(0, 0.5f));
        }

        static void FieldLabel(Transform parent, string name, string text, Vector2 topLeft)
        {
            var t = Text(parent, name, text, 16, Palette.InkMuted, FontStyles.Bold);
            t.characterSpacing = 12;
            t.alignment = TextAlignmentOptions.Left;
            Place(t, 0.5f, 1f, topLeft, new Vector2(400, 24), new Vector2(0, 0.5f));
        }

        static void Place(Component c, float ax, float ay, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        // Fill the parent, inset `x` at the sides, `y` at the bottom, and `top` (or `y`) at the top.
        static void Stretch(Component c, float x, float y, float? top = null)
        {
            var rt = (RectTransform)c.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(x, y);
            rt.offsetMax = new Vector2(-x, -(top ?? y));
        }

        static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = textFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        // Headings, numbers and the clock: Lilita One, like the web's --display.
        static TextMeshProUGUI Display(Transform parent, string name, string text, float size, Color color)
        {
            var t = Text(parent, name, text, size, color);
            t.font = displayFont;
            return t;
        }

        static TextMeshProUGUI SmallText(Component button, float size)
        {
            var t = button.GetComponentInChildren<TextMeshProUGUI>(true);
            t.fontSize = size;
            return t;
        }

        static RectTransform Button(Transform parent, string name, string label, Kind kind)
        {
            var rt = Box(parent, name, kind == Kind.Primary ? Palette.ButtonPrimary : kind == Kind.Ghost ? Palette.Panel : Palette.Button, kind != Kind.Primary);
            rt.sizeDelta = new Vector2(200, 64);
            var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = rt.GetComponent<UnityEngine.UI.Image>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            colors.colorMultiplier = 1.2f;
            colors.fadeDuration = 0.08f;
            b.colors = colors;
            var t = Text(rt, "Label", label, 28, kind == Kind.Primary ? Palette.InkOnAccent : Palette.Ink, FontStyles.Bold);
            Stretch(t, 8, 0);
            return rt;
        }

        static TMP_InputField Input(Transform parent, string name, string placeholder)
        {
            var go = TMP_DefaultControls.CreateInputField(UiResources);
            go.name = name;
            go.transform.SetParent(parent, false);
            var field = go.GetComponent<TMP_InputField>();
            field.image.sprite = round;
            field.image.type = UnityEngine.UI.Image.Type.Sliced;
            field.image.color = Palette.Bar;
            var l = Img(go.transform, "Line", roundLine);
            l.preserveAspect = false;
            l.type = UnityEngine.UI.Image.Type.Sliced;
            l.color = Palette.Line;
            var lrt = (RectTransform)l.transform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            l.transform.SetAsFirstSibling();
            var area = (RectTransform)field.textViewport;
            area.offsetMin = new Vector2(18, 6); area.offsetMax = new Vector2(-18, -6);
            field.textComponent.font = textFont;
            field.textComponent.fontSize = 28;
            field.textComponent.color = Palette.Ink;
            field.textComponent.alignment = TextAlignmentOptions.Left;
            var ph = (TextMeshProUGUI)field.placeholder;
            ph.font = textFont;
            ph.text = placeholder;
            ph.fontSize = 28;
            ph.fontStyle = FontStyles.Normal;
            ph.color = Palette.InkMuted;
            ph.alignment = TextAlignmentOptions.Left;
            field.characterLimit = 24;
            field.caretColor = Palette.Accent;
            field.caretWidth = 2;
            field.selectionColor = new Color(Palette.Accent.r, Palette.Accent.g, Palette.Accent.b, 0.35f);
            return field;
        }
    }
}
