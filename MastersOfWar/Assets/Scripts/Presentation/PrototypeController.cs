using System;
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
    /// H3-4 Sade Oynanabilir Prototip (Presentation Katmanı).
    /// Tüm oyun kuralları MastersOfWar.Core (Board, Game, FireAction) içinde çalışır;
    /// bu sınıf yalnızca iki 10x10 uGUI (GridLayoutGroup + 100 Button) tahtasını ekrana çizer ve tıklamaları Core'a iletir.
    /// </summary>
    public class PrototypeController : MonoBehaviour
    {
        [Header("4 Temel Durum Rengi")]
        [SerializeField] private Color unknownColor = new Color(0.18f, 0.34f, 0.52f, 1f);
        [SerializeField] private Color shipColor = new Color(0.35f, 0.72f, 0.45f, 1f);
        [SerializeField] private Color missColor = new Color(0.76f, 0.82f, 0.88f, 1f);
        [SerializeField] private Color hitColor = new Color(0.86f, 0.24f, 0.24f, 1f);
        [SerializeField] private Color sunkColor = new Color(0.24f, 0.24f, 0.28f, 1f);

        private Game game;
        private int placementPlayer = 0;
        private int placementShipIndex = 0;
        private bool isHorizontal = true;

        private Image[,] p1Cells;
        private Image[,] p2Cells;
        private Text statusText;
        private Text rotateButtonText;
        private Font uiFont;

        private void Start()
        {
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null)
                uiFont = Font.CreateDynamicFontFromOSFont("Arial", 20);

            EnsureEventSystem();
            BuildPrototypeUI();
            StartNewManualGame();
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

        private void StartNewManualGame()
        {
            game = new Game(GameRules.Classic(), startingPlayer: 0);
            placementPlayer = 0;
            placementShipIndex = 0;
            isHorizontal = true;
            UpdateRotateButtonLabel();
            RefreshAllVisuals();
        }

        private void StartQuickRandomMatch()
        {
            ulong seed = (ulong)DateTime.UtcNow.Ticks;
            game = new Game(GameRules.Classic(), new Rng(seed), startingPlayer: 0);
            RefreshAllVisuals();
        }

        private void ToggleOrientation()
        {
            isHorizontal = !isHorizontal;
            UpdateRotateButtonLabel();
            UpdateStatusText();
        }

        private void OnBoardCellClicked(int boardOwner, int x, int y)
        {
            if (game == null || game.IsGameOver)
                return;

            if (game.Phase == GamePhase.Placement)
            {
                if (boardOwner != placementPlayer)
                    return;

                int shipSize = game.Rules.FleetSizes[placementShipIndex];
                bool placed = game.Boards[placementPlayer].TryPlaceShip(shipSize, x, y, isHorizontal);
                if (!placed)
                    return;

                placementShipIndex++;
                if (placementShipIndex >= game.Rules.FleetSizes.Length)
                {
                    if (placementPlayer == 0)
                    {
                        placementPlayer = 1;
                        placementShipIndex = 0;
                    }
                    else
                    {
                        game.StartBattle();
                    }
                }

                RefreshAllVisuals();
            }
            else if (game.Phase == GamePhase.PlayerTurn)
            {
                // Oyuncu yalnızca rakip tahtaya ateş edebilir
                int targetOwner = 1 - game.CurrentPlayer;
                if (boardOwner != targetOwner)
                    return;

                // Daha önce vurulmuş kareye tıklamayı yoksay
                if (game.Boards[targetOwner].IsShot(x, y))
                    return;

                game.Apply(new FireAction(x, y));
                RefreshAllVisuals();
            }
        }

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
                // Yalnızca sırası gelen oyuncunun kendi yerleştirme tahtasındaki gemiler görünür
                if (boardOwner == placementPlayer && game.Boards[boardOwner].GetShipAt(x, y) != null)
                    return shipColor;

                return unknownColor;
            }

            // Savaşta ve oyun sonunda rakibin gözlem katmanından (BoardView) durum okunur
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
                    // Oyun bittiğinde batmayan gemileri de göster
                    if (game.IsGameOver && game.Boards[boardOwner].GetShipAt(x, y) != null)
                        return shipColor;
                    return unknownColor;
            }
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
                statusText.text = $"PLAYER {placementPlayer + 1} PLACEMENT ({side})  |  Ship Size: {shipSize}  |  Dir: {dir} (R / Right-Click)";
            }
            else if (game.Phase == GamePhase.PlayerTurn)
            {
                string targetSide = game.CurrentPlayer == 0 ? "RIGHT BOARD" : "LEFT BOARD";
                statusText.text = $"PLAYER {game.CurrentPlayer + 1}'S TURN  |  Fire at {targetSide}  |  Turn: {game.TurnCount + 1}";
            }
            else
            {
                statusText.text = $"GAME OVER!  PLAYER {game.Winner + 1} WINS in {game.TurnCount} turns!";
            }
        }

        private void UpdateRotateButtonLabel()
        {
            if (rotateButtonText != null)
                rotateButtonText.text = isHorizontal ? "Dir: Horizontal (R)" : "Dir: Vertical (R)";
        }

        // --- uGUI (Canvas + GridLayoutGroup + 200 Button) Otomatik Kurulumu ---

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null)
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

            // Koyu arka plan
            GameObject bg = CreateUIObject("Background", canvasObj.transform);
            RectTransform bgRect = bg.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            bg.AddComponent<Image>().color = new Color(0.09f, 0.12f, 0.17f, 1f);

            // Üst durum yazısı
            statusText = CreateLabel("StatusText", canvasObj.transform, new Vector2(0, 455), new Vector2(1600, 70), 32, Color.white);

            // Tahta başlıkları
            CreateLabel("P1Title", canvasObj.transform, new Vector2(-420, 345), new Vector2(600, 45), 26, new Color(0.85f, 0.9f, 1f));
            canvasObj.transform.Find("P1Title").GetComponent<Text>().text = "PLAYER 1 BOARD";

            CreateLabel("P2Title", canvasObj.transform, new Vector2(420, 345), new Vector2(600, 45), 26, new Color(0.85f, 0.9f, 1f));
            canvasObj.transform.Find("P2Title").GetComponent<Text>().text = "PLAYER 2 BOARD";

            // İki 10x10 uGUI GridLayoutGroup tahtası
            p1Cells = CreateBoardGrid("Player1Grid", canvasObj.transform, boardOwner: 0, new Vector2(-420, -10));
            p2Cells = CreateBoardGrid("Player2Grid", canvasObj.transform, boardOwner: 1, new Vector2(420, -10));

            // Alt kontrol butonları
            Button rotateBtn = CreateControlButton("RotateButton", canvasObj.transform, new Vector2(-300, -430), new Vector2(260, 56), "Dir: Horizontal (R)", new Color(0.24f, 0.36f, 0.52f));
            rotateButtonText = rotateBtn.GetComponentInChildren<Text>();
            rotateBtn.onClick.AddListener(ToggleOrientation);

            Button quickBtn = CreateControlButton("QuickStartButton", canvasObj.transform, new Vector2(0, -430), new Vector2(300, 56), "Quick Start (Random)", new Color(0.18f, 0.56f, 0.36f));
            quickBtn.onClick.AddListener(StartQuickRandomMatch);

            Button resetBtn = CreateControlButton("RestartButton", canvasObj.transform, new Vector2(300, -430), new Vector2(240, 56), "Restart Manual", new Color(0.62f, 0.24f, 0.24f));
            resetBtn.onClick.AddListener(StartNewManualGame);
        }

        private Image[,] CreateBoardGrid(string name, Transform parent, int boardOwner, Vector2 position)
        {
            const int gridSize = 10;
            Image[,] images = new Image[gridSize, gridSize];

            GameObject gridObj = CreateUIObject(name, parent);
            RectTransform rect = gridObj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(620, 620);

            GridLayoutGroup grid = gridObj.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(58, 58);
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

            Text text = CreateLabel("Label", obj.transform, Vector2.zero, size, 22, Color.white);
            text.text = label;

            return btn;
        }
    }
}