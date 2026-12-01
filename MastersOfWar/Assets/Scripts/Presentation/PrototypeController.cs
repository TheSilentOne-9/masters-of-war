using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using MastersOfWar.Core;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace MastersOfWar.Presentation
{
    /// <summary>
    /// H5 Oynanabilir Prototip (Presentation Katmanı).
    /// Yerel 2 Kişilik (Manuel / Hızlı) ve AI'a Karşı (Kolay: AI-0, Orta: AI-1, Zor: AI-2) modlarını destekler.
    /// Tüm oyun kuralları ve yapay zekâ kararları MastersOfWar.Core içinde çalışır.
    /// </summary>
    public class PrototypeController : MonoBehaviour
    {
        [Header("Durum Renkleri")]
        [SerializeField] private Color unknownColor = new Color(0.18f, 0.34f, 0.52f, 1f);
        [SerializeField] private Color shipColor = new Color(0.35f, 0.72f, 0.45f, 1f);
        [SerializeField] private Color missColor = new Color(0.76f, 0.82f, 0.88f, 1f);
        [SerializeField] private Color hitColor = new Color(0.86f, 0.24f, 0.24f, 1f);
        [SerializeField] private Color sunkColor = new Color(0.24f, 0.24f, 0.28f, 1f);

        [Header("AI Ayarları")]
        [SerializeField] private float aiMoveDelaySeconds = 0.5f;

        private Game game;
        private IAiPlayer aiPlayer;
        private Rng aiRng;
        private string aiLabel = string.Empty;
        private bool isVsAI;
        private bool isAiThinking;

        private int placementPlayer;
        private int placementShipIndex;
        private bool isHorizontal = true;

        private Image[,] p1Cells;
        private Image[,] p2Cells;
        private Text statusText;
        private Text p1TitleText;
        private Text p2TitleText;
        private Text rotateButtonText;
        private Font uiFont;

        private void Start()
        {
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null)
                uiFont = Font.CreateDynamicFontFromOSFont("Arial", 20);

            EnsureEventSystem();
            BuildPrototypeUI();
            StartVsAiGame(new ProbabilityAI(), "HARD (AI-2)");
        }

        private void Update()
        {
            if (game != null && game.Phase == GamePhase.Placement && WasRotatePressed())
            {
                ToggleOrientation();
            }
        }

        private bool WasRotatePressed()
        {
#if ENABLE_INPUT_SYSTEM
            bool keyR = Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
            bool rightClick = Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
            return keyR || rightClick;
#else
            return Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(1);
#endif
        }

        // --- Oyun Başlatma Modları ---

        private void ResetMatchState()
        {
            StopAllCoroutines();
            isAiThinking = false;
            placementPlayer = 0;
            placementShipIndex = 0;
            isHorizontal = true;
            UpdateRotateButtonLabel();
        }

        private void StartTwoPlayerManual()
        {
            ResetMatchState();
            isVsAI = false;
            aiPlayer = null;
            aiLabel = string.Empty;

            game = new Game(GameRules.Classic(), startingPlayer: 0);
            UpdateBoardTitles();
            RefreshAllVisuals();
        }

        private void StartTwoPlayerQuick()
        {
            ResetMatchState();
            isVsAI = false;
            aiPlayer = null;
            aiLabel = string.Empty;

            ulong seed = (ulong)DateTime.UtcNow.Ticks;
            game = new Game(GameRules.Classic(), new Rng(seed), startingPlayer: 0);
            UpdateBoardTitles();
            RefreshAllVisuals();
        }

        private void StartVsAiGame(IAiPlayer ai, string label)
        {
            ResetMatchState();
            isVsAI = true;
            aiPlayer = ai;
            aiLabel = label;

            ulong seed = (ulong)DateTime.UtcNow.Ticks;
            aiRng = new Rng(seed ^ 0x5DEECE66DUL);
            game = new Game(GameRules.Classic(), startingPlayer: 0);

            // AI filosunu (Sağ Tahta) otomatik rastgele yerleştir
            Game.PlaceFleetRandomly(game.Boards[1], game.Rules.FleetSizes, new Rng(seed));
            UpdateBoardTitles();
            RefreshAllVisuals();
        }

        private void RandomizeCurrentPlacementBoard()
        {
            if (game == null || game.Phase != GamePhase.Placement)
                return;

            // Mevcut oyuncunun tahtasını sıfırla ve 5 gemiyi rastgele yerleştir
            game.Boards[placementPlayer].Ships.Clear();
            ulong seed = (ulong)DateTime.UtcNow.Ticks ^ ((ulong)placementPlayer + 1UL);
            Game.PlaceFleetRandomly(game.Boards[placementPlayer], game.Rules.FleetSizes, new Rng(seed));

            AdvanceAfterFleetPlaced();
            RefreshAllVisuals();
        }

        private void ToggleOrientation()
        {
            isHorizontal = !isHorizontal;
            UpdateRotateButtonLabel();
            UpdateStatusText();
        }

        // --- Tahta Tıklama ve AI Hamlesi ---

        private void OnBoardCellClicked(int boardOwner, int x, int y)
        {
            if (game == null || game.IsGameOver || isAiThinking)
                return;

            if (game.Phase == GamePhase.Placement)
            {
                if (boardOwner != placementPlayer)
                    return;

                int shipSize = game.Rules.FleetSizes[placementShipIndex];
                if (!game.Boards[placementPlayer].TryPlaceShip(shipSize, x, y, isHorizontal))
                    return;

                placementShipIndex++;
                if (placementShipIndex >= game.Rules.FleetSizes.Length)
                {
                    AdvanceAfterFleetPlaced();
                }

                RefreshAllVisuals();
            }
            else if (game.Phase == GamePhase.PlayerTurn)
            {
                // AI sırasındayken insan tıklamasını yoksay
                if (isVsAI && game.CurrentPlayer == 1)
                    return;

                int targetOwner = 1 - game.CurrentPlayer;
                if (boardOwner != targetOwner)
                    return;

                if (game.Boards[targetOwner].IsShot(x, y))
                    return;

                game.Apply(new FireAction(x, y));
                RefreshAllVisuals();

                if (isVsAI && !game.IsGameOver && game.CurrentPlayer == 1)
                {
                    StartCoroutine(ExecuteAiTurnRoutine());
                }
            }
        }

        private void AdvanceAfterFleetPlaced()
        {
            if (isVsAI)
            {
                // AI filosu zaten yerleştirildiği için doğrudan savaşı başlat
                game.StartBattle();
            }
            else if (placementPlayer == 0)
            {
                placementPlayer = 1;
                placementShipIndex = 0;
            }
            else
            {
                game.StartBattle();
            }
        }

        private IEnumerator ExecuteAiTurnRoutine()
        {
            isAiThinking = true;
            UpdateStatusText();

            yield return new WaitForSeconds(aiMoveDelaySeconds);

            if (game != null && !game.IsGameOver && game.CurrentPlayer == 1 && aiPlayer != null)
            {
                BoardView aiView = game.GetView(1);
                GameAction action = aiPlayer.ChooseAction(aiView, aiRng);
                game.Apply(action);
            }

            isAiThinking = false;
            RefreshAllVisuals();
        }

        // --- Görsel Güncelleme ---

        private void RefreshAllVisuals()
        {
            int size = game.Rules.BoardSize;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    p1Cells[x, y].color = GetCellColor(boardOwner: 0, x, y);
                    p2Cells[x, y].color = GetCellColor(boardOwner: 1, x, y);
                }
            }

            UpdateStatusText();
        }

        private Color GetCellColor(int boardOwner, int x, int y)
        {
            if (game.Phase == GamePhase.Placement)
            {
                if (boardOwner == placementPlayer && game.Boards[boardOwner].GetShipAt(x, y) != null)
                    return shipColor;

                return unknownColor;
            }

            int attackerIndex = 1 - boardOwner;
            BoardView view = game.GetView(attackerIndex);
            CellState state = view[x, y];

            switch (state)
            {
                case CellState.Miss:
                    return missColor;
                case CellState.Hit:
                    return hitColor;
                case CellState.Sunk:
                    return sunkColor;
                default:
                    // AI'a karşı oynarken insan kendi gemilerini (Sol Tahta) görebilir; oyun bitince tüm gemiler açılır
                    bool showIntactShip = (isVsAI && boardOwner == 0) || game.IsGameOver;
                    if (showIntactShip && game.Boards[boardOwner].GetShipAt(x, y) != null)
                        return shipColor;

                    return unknownColor;
            }
        }

        private void UpdateBoardTitles()
        {
            if (p1TitleText != null)
                p1TitleText.text = isVsAI ? "YOUR BOARD (PLAYER 1)" : "PLAYER 1 BOARD";

            if (p2TitleText != null)
                p2TitleText.text = isVsAI ? $"AI BOARD — {aiLabel}" : "PLAYER 2 BOARD";
        }

        private void UpdateStatusText()
        {
            if (statusText == null || game == null)
                return;

            if (game.Phase == GamePhase.Placement)
            {
                int shipSize = game.Rules.FleetSizes[placementShipIndex];
                string side = placementPlayer == 0 ? "LEFT BOARD" : "RIGHT BOARD";
                string dir = isHorizontal ? "Horizontal" : "Vertical";
                string who = isVsAI ? "YOUR" : $"PLAYER {placementPlayer + 1}";
                statusText.text = $"{who} PLACEMENT ({side})  |  Ship Size: {shipSize}  |  Dir: {dir} (R / Right-Click)";
            }
            else if (game.Phase == GamePhase.PlayerTurn)
            {
                if (isVsAI)
                {
                    statusText.text = isAiThinking
                        ? $"AI ({aiLabel}) IS THINKING...  |  Turn: {game.TurnCount + 1}"
                        : $"YOUR TURN  |  Fire at RIGHT BOARD (AI)  |  Turn: {game.TurnCount + 1}";
                }
                else
                {
                    string targetSide = game.CurrentPlayer == 0 ? "RIGHT BOARD" : "LEFT BOARD";
                    statusText.text = $"PLAYER {game.CurrentPlayer + 1}'S TURN  |  Fire at {targetSide}  |  Turn: {game.TurnCount + 1}";
                }
            }
            else
            {
                string winnerName = isVsAI
                    ? (game.Winner == 0 ? "YOU WIN!" : $"AI ({aiLabel}) WINS!")
                    : $"PLAYER {game.Winner + 1} WINS!";
                statusText.text = $"GAME OVER!  {winnerName}  (Total Turns: {game.TurnCount})";
            }
        }

        private void UpdateRotateButtonLabel()
        {
            if (rotateButtonText != null)
                rotateButtonText.text = isHorizontal ? "Dir: Horizontal (R)" : "Dir: Vertical (R)";
        }

        // --- uGUI (Canvas + GridLayoutGroup + 200 Button) Kurulumu ---

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
                return;

            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        private void BuildPrototypeUI()
        {
            GameObject canvasObj = new GameObject("PrototypeCanvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();

            GameObject bg = CreateUIObject("Background", canvasObj.transform);
            RectTransform bgRect = bg.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            bg.AddComponent<Image>().color = new Color(0.09f, 0.12f, 0.17f, 1f);

            statusText = CreateLabel("StatusText", canvasObj.transform, new Vector2(0, 465), new Vector2(1780, 64), 30, Color.white);

            p1TitleText = CreateLabel("P1Title", canvasObj.transform, new Vector2(-420, 365), new Vector2(600, 44), 25, new Color(0.85f, 0.9f, 1f));
            p2TitleText = CreateLabel("P2Title", canvasObj.transform, new Vector2(420, 365), new Vector2(600, 44), 25, new Color(0.85f, 0.9f, 1f));

            p1Cells = CreateBoardGrid("Player1Grid", canvasObj.transform, boardOwner: 0, new Vector2(-420, 20));
            p2Cells = CreateBoardGrid("Player2Grid", canvasObj.transform, boardOwner: 1, new Vector2(420, 20));

            // Üst buton satırı: Yerleştirme yardımcıları
            Button rotateBtn = CreateControlButton("RotateButton", canvasObj.transform, new Vector2(-170, -370), new Vector2(280, 50), "Dir: Horizontal (R)", new Color(0.24f, 0.36f, 0.52f));
            rotateButtonText = rotateBtn.GetComponentInChildren<Text>();
            rotateBtn.onClick.AddListener(ToggleOrientation);

            Button randBtn = CreateControlButton("RandomizeFleetButton", canvasObj.transform, new Vector2(170, -370), new Vector2(300, 50), "Randomize My Fleet", new Color(0.22f, 0.52f, 0.44f));
            randBtn.onClick.AddListener(RandomizeCurrentPlacementBoard);

            // Alt buton satırı: Oyun Modları (2 Kişilik ve 3 Seviyeli AI)
            CreateControlButton("Mode2PManual", canvasObj.transform, new Vector2(-560, -445), new Vector2(245, 54), "2P Manual", new Color(0.32f, 0.38f, 0.48f))
                .onClick.AddListener(StartTwoPlayerManual);

            CreateControlButton("Mode2PQuick", canvasObj.transform, new Vector2(-280, -445), new Vector2(245, 54), "2P Quick", new Color(0.26f, 0.44f, 0.56f))
                .onClick.AddListener(StartTwoPlayerQuick);

            CreateControlButton("ModeAiEasy", canvasObj.transform, new Vector2(0, -445), new Vector2(245, 54), "vs AI: Easy", new Color(0.22f, 0.54f, 0.34f))
                .onClick.AddListener(() => StartVsAiGame(new RandomAI(), "EASY (AI-0)"));

            CreateControlButton("ModeAiMedium", canvasObj.transform, new Vector2(280, -445), new Vector2(245, 54), "vs AI: Medium", new Color(0.72f, 0.48f, 0.16f))
                .onClick.AddListener(() => StartVsAiGame(new HuntTargetAI(), "MEDIUM (AI-1)"));

            CreateControlButton("ModeAiHard", canvasObj.transform, new Vector2(560, -445), new Vector2(245, 54), "vs AI: Hard", new Color(0.68f, 0.22f, 0.24f))
                .onClick.AddListener(() => StartVsAiGame(new ProbabilityAI(), "HARD (AI-2)"));
        }

        private Image[,] CreateBoardGrid(string name, Transform parent, int boardOwner, Vector2 position)
        {
            const int gridSize = 10;
            Image[,] images = new Image[gridSize, gridSize];

            GameObject gridObj = CreateUIObject(name, parent);
            RectTransform rect = gridObj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(600, 600);

            GridLayoutGroup grid = gridObj.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(56, 56);
            grid.spacing = new Vector2(4, 4);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = gridSize;
            grid.childAlignment = TextAnchor.MiddleCenter;

            for (int y = 0; y < gridSize; y++)
            {
                for (int x = 0; x < gridSize; x++)
                {
                    int cx = x;
                    int cy = y;

                    GameObject cellObj = CreateUIObject($"Cell_{cx}_{cy}", gridObj.transform);
                    Image img = cellObj.AddComponent<Image>();
                    img.color = unknownColor;

                    Button btn = cellObj.AddComponent<Button>();
                    btn.targetGraphic = img;
                    btn.onClick.AddListener(() => OnBoardCellClicked(boardOwner, cx, cy));

                    images[cx, cy] = img;
                }
            }

            return images;
        }

        private GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private Text CreateLabel(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color)
        {
            GameObject obj = CreateUIObject(name, parent);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Text text = obj.AddComponent<Text>();
            text.font = uiFont;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            return text;
        }

        private Button CreateControlButton(string name, Transform parent, Vector2 position, Vector2 size, string label, Color bgColor)
        {
            GameObject obj = CreateUIObject(name, parent);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image img = obj.AddComponent<Image>();
            img.color = bgColor;

            Button btn = obj.AddComponent<Button>();
            btn.targetGraphic = img;

            Text text = CreateLabel("Label", obj.transform, Vector2.zero, size, 21, Color.white);
            text.text = label;

            return btn;
        }
    }
}