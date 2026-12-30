using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// H8 Tactical UI & Playable Game Controller (Presentation Layer).
    /// Features: Main Menu (1 vs 1 / 1 vs AI + difficulty selector), Placement side-panel indicator,
    /// ship-bound abilities (Sonar, Heavy Attack, Shield via side fleet cards), hover previews,
    /// A-J / 1-10 coordinates, Alive/Shielded/Sunk cards, post-game full board reveal before Game Over modal.
    /// All game rules and AI logic remain strictly isolated inside MastersOfWar.Core.
    /// </summary>
    public class PrototypeController : MonoBehaviour
    {
        private enum SelectedTool
        {
            Fire,
            Sonar,
            HeavyAttack,
            Shield
        }

        [Header("Naval Dark Theme Palette")]
        [SerializeField] private Color bgColor = new Color(0.045f, 0.082f, 0.145f, 1f);
        [SerializeField] private Color panelColor = new Color(0.075f, 0.130f, 0.215f, 0.96f);
        [SerializeField] private Color panelBorderColor = new Color(0.18f, 0.42f, 0.62f, 0.85f);

        [Header("Board Cell Colors")]
        [SerializeField] private Color unknownColor = new Color(0.11f, 0.22f, 0.36f, 1f);
        [SerializeField] private Color knownEmptyColor = new Color(0.08f, 0.15f, 0.24f, 1f);
        [SerializeField] private Color sonarZoneColor = new Color(0.13f, 0.38f, 0.46f, 1f);
        [SerializeField] private Color shipColor = new Color(0.24f, 0.58f, 0.42f, 1f);
        [SerializeField] private Color shieldedShipColor = new Color(0.22f, 0.56f, 0.86f, 1f);
        [SerializeField] private Color missColor = new Color(0.28f, 0.36f, 0.46f, 1f);
        [SerializeField] private Color hitColor = new Color(0.84f, 0.24f, 0.22f, 1f);
        [SerializeField] private Color blockedColor = new Color(0.26f, 0.64f, 0.92f, 1f);
        [SerializeField] private Color sunkColor = new Color(0.19f, 0.15f, 0.19f, 1f);

        [Header("Hover Preview Colors")]
        [SerializeField] private Color previewValidColor = new Color(0.24f, 0.82f, 0.54f, 1f);
        [SerializeField] private Color previewInvalidColor = new Color(0.88f, 0.22f, 0.26f, 1f);
        [SerializeField] private Color previewSonarColor = new Color(0.16f, 0.78f, 0.86f, 1f);
        [SerializeField] private Color previewHeavyColor = new Color(0.95f, 0.60f, 0.16f, 1f);

        [Header("AI Settings")]
        [SerializeField] private float aiMoveDelaySeconds = 0.55f;

        private Game game;
        private IAiPlayer aiPlayer;
        private Rng aiRng;
        private string aiLabel = "HARD (AI-2)";
        private bool isVsAI = true;
        private bool isAiThinking;
        private bool abilitiesEnabled = true;

        private int placementPlayer;
        private int placementShipIndex;
        private bool isHorizontal = true;
        private SelectedTool selectedTool = SelectedTool.Fire;

        // Hover tracking
        private int hoverBoard = -1;
        private int hoverX = -1;
        private int hoverY = -1;

        // Root screen containers
        private GameObject mainMenuRoot;
        private GameObject mainMenuButtonsGroup;
        private GameObject aiDifficultyGroup;
        private GameObject gameplayRoot;

        // Cell references (image + symbol text)
        private Image[,] p1Cells;
        private Image[,] p2Cells;
        private Text[,] p1Symbols;
        private Text[,] p2Symbols;

        // HUD text elements
        private Text statusText;
        private Text combatLogText;
        private Text p1TitleText;
        private Text p2TitleText;
        private Text p1FleetHeaderText;
        private Text p2FleetHeaderText;
        private Text rotateButtonText;
        private Text abilitiesToggleText;

        // Action bar buttons
        private Button fireBtn;
        private Button sonarBtn;
        private Button heavyBtn;
        private Button shieldBtn;
        private Text fireBtnText;
        private Text sonarBtnText;
        private Text heavyBtnText;
        private Text shieldBtnText;
        private GameObject viewResultsBtnObj;

        // Side fleet cards (5 per player; Alive/Shielded/Sunk only — clickable for Shield)
        private Button[] p1CardButtons;
        private Image[] p1CardBgs;
        private Outline[] p1CardOutlines;
        private Text[] p1CardStatuses;

        private Button[] p2CardButtons;
        private Image[] p2CardBgs;
        private Outline[] p2CardOutlines;
        private Text[] p2CardStatuses;

        // Game Over modal
        private GameObject gameOverOverlay;
        private Text gameOverTitleText;
        private Text gameOverStatsText;

        // Responsive scaling & procedural rounded UI sprites (v1.1)
        private CanvasScaler canvasScaler;
        private GameObject portraitHintBanner;
        private int lastScreenWidth;
        private int lastScreenHeight;
        private Sprite roundedPanelSprite;
        private Sprite roundedCellSprite;

        private Font uiFont;

        private static readonly string[] ShipDisplayNames =
        {
            "Carrier (5)",
            "Battleship (4)",
            "Destroyer (3)",
            "Cruiser (3)",
            "Submarine (2)"
        };

        private static readonly string[] ShipAbilityTags =
        {
            "",
            "[Shield]",
            "[Heavy]",
            "",
            "[Sonar]"
        };

        private void Start()
        {
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null)
                uiFont = Font.CreateDynamicFontFromOSFont("Arial", 20);

            roundedPanelSprite = CreateRoundedRectSprite(64, 14);
            roundedCellSprite = CreateRoundedRectSprite(32, 6);

            EnsureEventSystem();
            BuildAllUI();
            UpdateCanvasScaling(force: true);
            ShowMainMenu();
        }

        private void Update()
        {
            UpdateCanvasScaling(force: false);

            if (game == null || game.IsGameOver || gameplayRoot == null || !gameplayRoot.activeSelf)
                return;

            bool canRotate = game.Phase == GamePhase.Placement
                || (game.Phase == GamePhase.PlayerTurn && selectedTool == SelectedTool.HeavyAttack);

            if (canRotate && WasRotatePressed())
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

        // --- Screen Navigation ---

        private void ShowMainMenu()
        {
            StopAllCoroutines();
            isAiThinking = false;
            game = null;

            if (gameOverOverlay != null) gameOverOverlay.SetActive(false);
            if (gameplayRoot != null) gameplayRoot.SetActive(false);
            if (mainMenuRoot != null) mainMenuRoot.SetActive(true);
            if (mainMenuButtonsGroup != null) mainMenuButtonsGroup.SetActive(true);
            if (aiDifficultyGroup != null) aiDifficultyGroup.SetActive(false);
        }

        private void ShowAiDifficultyMenu()
        {
            if (mainMenuButtonsGroup != null) mainMenuButtonsGroup.SetActive(false);
            if (aiDifficultyGroup != null) aiDifficultyGroup.SetActive(true);
        }

        private void ShowGameplayScreen()
        {
            if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
            if (gameplayRoot != null) gameplayRoot.SetActive(true);
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // --- Match Setup & Modes ---

        private AbilityLoadout CreateCurrentLoadout()
        {
            return abilitiesEnabled ? AbilityLoadout.CoreThree() : AbilityLoadout.None();
        }

        private void ResetMatchState()
        {
            StopAllCoroutines();
            isAiThinking = false;
            placementPlayer = 0;
            placementShipIndex = 0;
            isHorizontal = true;
            selectedTool = SelectedTool.Fire;
            hoverBoard = -1;
            hoverX = -1;
            hoverY = -1;

            if (gameOverOverlay != null)
                gameOverOverlay.SetActive(false);
            if (viewResultsBtnObj != null)
                viewResultsBtnObj.SetActive(false);

            ShowGameplayScreen();
            SetCombatLog("Deploy your 5-ship fleet on the left board, or click Randomize Fleet.");
            UpdateRotateButtonLabel();
        }

        private void StartTwoPlayerManual()
        {
            ResetMatchState();
            isVsAI = false;
            aiPlayer = null;
            aiLabel = string.Empty;

            game = new Game(GameRules.Classic(), CreateCurrentLoadout(), CreateCurrentLoadout(), startingPlayer: 0);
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
            game = new Game(GameRules.Classic(), new Rng(seed), CreateCurrentLoadout(), CreateCurrentLoadout(), startingPlayer: 0);
            SetCombatLog("Quick 2P match started. Player 1 fires first.");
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
            game = new Game(GameRules.Classic(), CreateCurrentLoadout(), CreateCurrentLoadout(), startingPlayer: 0);

            Game.PlaceFleetRandomly(game.Boards[1], game.Rules.FleetSizes, new Rng(seed));
            UpdateBoardTitles();
            RefreshAllVisuals();
        }

        private void RestartCurrentMode()
        {
            if (isVsAI)
            {
                if (aiPlayer is RandomAI)
                    StartVsAiGame(new RandomAI(), "EASY (AI-0)");
                else if (aiPlayer is HuntTargetAI)
                    StartVsAiGame(new HuntTargetAI(), "MEDIUM (AI-1)");
                else
                    StartVsAiGame(new ProbabilityAI(), "HARD (AI-2)");
            }
            else
            {
                StartTwoPlayerManual();
            }
        }

        private void ToggleAbilitiesMode()
        {
            abilitiesEnabled = !abilitiesEnabled;
            if (abilitiesToggleText != null)
                abilitiesToggleText.text = abilitiesEnabled ? "Abilities: ON" : "Abilities: OFF";

            if (game != null)
                RestartCurrentMode();
        }

        private void RandomizeCurrentPlacementBoard()
        {
            if (game == null || game.Phase != GamePhase.Placement)
                return;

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
            RefreshAllVisuals();
        }

        private void SelectTool(SelectedTool tool)
        {
            if (game == null || game.Phase != GamePhase.PlayerTurn || isAiThinking)
                return;

            int active = game.CurrentPlayer;
            if (tool == SelectedTool.Sonar && !game.CanUseAbility(active, AbilityType.Sonar)) return;
            if (tool == SelectedTool.HeavyAttack && !game.CanUseAbility(active, AbilityType.HeavyAttack)) return;
            if (tool == SelectedTool.Shield && !game.CanUseAbility(active, AbilityType.Shield)) return;

            selectedTool = tool;
            RefreshAllVisuals();
        }

        // --- Hover & Click Handlers ---

        private void OnCellHoverEnter(int boardOwner, int x, int y)
        {
            hoverBoard = boardOwner;
            hoverX = x;
            hoverY = y;
            RefreshBoardGridsOnly();
        }

        private void OnCellHoverExit(int boardOwner, int x, int y)
        {
            if (hoverBoard == boardOwner && hoverX == x && hoverY == y)
            {
                hoverBoard = -1;
                hoverX = -1;
                hoverY = -1;
                RefreshBoardGridsOnly();
            }
        }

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
                return;
            }

            if (game.Phase != GamePhase.PlayerTurn)
                return;

            if (isVsAI && game.CurrentPlayer == 1)
                return;

            // Shield is applied ONLY via the side fleet cards, never by clicking the board.
            if (selectedTool == SelectedTool.Shield)
                return;

            int active = game.CurrentPlayer;
            int enemy = 1 - active;
            GameAction executed = null;

            switch (selectedTool)
            {
                case SelectedTool.Fire:
                    if (boardOwner != enemy || game.Boards[enemy].IsShot(x, y))
                        return;
                    executed = new FireAction(x, y);
                    break;

                case SelectedTool.Sonar:
                    if (boardOwner != enemy || !game.CanUseAbility(active, AbilityType.Sonar))
                        return;
                    int sx = Math.Min(x, game.Rules.BoardSize - 2);
                    int sy = Math.Min(y, game.Rules.BoardSize - 2);
                    executed = new SonarAction(sx, sy);
                    break;

                case SelectedTool.HeavyAttack:
                    if (boardOwner != enemy || !game.CanUseAbility(active, AbilityType.HeavyAttack))
                        return;
                    int hx2 = isHorizontal ? x + 1 : x;
                    int hy2 = isHorizontal ? y : y + 1;
                    if (!game.Boards[enemy].IsWithinBounds(hx2, hy2))
                        return;
                    if (game.Boards[enemy].IsShot(x, y) || game.Boards[enemy].IsShot(hx2, hy2))
                        return;
                    executed = new HeavyAttackAction(x, y, isHorizontal);
                    break;
            }

            if (executed == null)
                return;

            CommitHumanAction(executed, active);
        }

        private void OnShipCardClicked(int boardOwner, int shipIndex)
        {
            if (game == null || game.Phase != GamePhase.PlayerTurn || game.IsGameOver || isAiThinking)
                return;

            if (isVsAI && game.CurrentPlayer == 1)
                return;

            if (selectedTool != SelectedTool.Shield)
                return;

            int active = game.CurrentPlayer;
            if (boardOwner != active || !game.CanUseAbility(active, AbilityType.Shield))
                return;

            List<Ship> ships = game.Boards[active].Ships;
            if (shipIndex < 0 || shipIndex >= ships.Count)
                return;

            Ship target = ships[shipIndex];
            if (target.IsSunk || target.IsShielded)
                return;

            CommitHumanAction(new ShieldAction(shipIndex), active);
        }

        private void CommitHumanAction(GameAction executed, int activePlayer)
        {
            game.Apply(executed);
            selectedTool = SelectedTool.Fire;
            SetCombatLog(FormatActionLog(executed, activePlayer));
            RefreshAllVisuals();

            if (game.IsGameOver)
            {
                EnterPostGameReveal();
                return;
            }

            if (isVsAI && game.CurrentPlayer == 1)
            {
                StartCoroutine(ExecuteAiTurnRoutine());
            }
        }

        private void AdvanceAfterFleetPlaced()
        {
            if (isVsAI)
            {
                game.StartBattle();
                SetCombatLog("Fleet deployed! Battle stations — your turn to strike.");
            }
            else if (placementPlayer == 0)
            {
                placementPlayer = 1;
                placementShipIndex = 0;
                SetCombatLog("Player 1 fleet ready. Player 2, deploy your ships on the right board.");
            }
            else
            {
                game.StartBattle();
                SetCombatLog("Both fleets deployed! Player 1 fires first.");
            }
        }

        private IEnumerator ExecuteAiTurnRoutine()
        {
            isAiThinking = true;
            RefreshAllVisuals();

            yield return new WaitForSeconds(aiMoveDelaySeconds);

            if (game != null && !game.IsGameOver && game.CurrentPlayer == 1 && aiPlayer != null)
            {
                BoardView aiView = game.GetView(1);
                GameAction action = aiPlayer.ChooseAction(aiView, aiRng);
                game.Apply(action);
                SetCombatLog(FormatActionLog(action, 1));
            }

            isAiThinking = false;
            RefreshAllVisuals();

            if (game != null && game.IsGameOver)
            {
                EnterPostGameReveal();
            }
        }

        /// <summary>
        /// Keeps both boards completely revealed so players can inspect all ship positions
        /// before opening the Game Over summary modal.
        /// </summary>
        private void EnterPostGameReveal()
        {
            if (viewResultsBtnObj != null)
                viewResultsBtnObj.SetActive(true);
            RefreshAllVisuals();
        }

        // --- Visual Refresh & Hover Preview ---

        private void RefreshAllVisuals()
        {
            RefreshBoardGridsOnly();
            UpdateStatusText();
            UpdateAbilityButtons();
            UpdateFleetCards();
        }

        private void RefreshBoardGridsOnly()
        {
            if (game == null)
                return;

            int size = game.Rules.BoardSize;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    ApplyCellVisual(0, x, y, p1Cells[x, y], p1Symbols[x, y]);
                    ApplyCellVisual(1, x, y, p2Cells[x, y], p2Symbols[x, y]);
                }
            }

            ApplyHoverPreviewOverlay();
        }

        private void ApplyCellVisual(int boardOwner, int x, int y, Image img, Text sym)
        {
            sym.text = string.Empty;
            sym.color = Color.white;

            if (game.Phase == GamePhase.Placement)
            {
                if (boardOwner == placementPlayer && game.Boards[boardOwner].GetShipAt(x, y) != null)
                {
                    img.color = shipColor;
                    sym.text = "■";
                    sym.color = new Color(0.85f, 1f, 0.9f, 0.85f);
                }
                else
                {
                    img.color = unknownColor;
                }
                return;
            }

            int attackerIndex = 1 - boardOwner;
            BoardView view = game.GetView(attackerIndex);
            CellState state = view[x, y];

            switch (state)
            {
                case CellState.Miss:
                    img.color = missColor;
                    sym.text = "•";
                    sym.color = new Color(0.75f, 0.84f, 0.94f, 0.9f);
                    break;

                case CellState.Hit:
                    img.color = hitColor;
                    sym.text = "✕";
                    sym.color = Color.white;
                    break;

                case CellState.Blocked:
                    img.color = blockedColor;
                    sym.text = "◈";
                    sym.color = Color.white;
                    break;

                case CellState.Sunk:
                    img.color = sunkColor;
                    sym.text = "✖";
                    sym.color = new Color(0.95f, 0.35f, 0.35f, 1f);
                    break;

                case CellState.KnownEmpty:
                    img.color = knownEmptyColor;
                    sym.text = "·";
                    sym.color = new Color(0.45f, 0.65f, 0.78f, 0.7f);
                    break;

                default:
                    bool showIntactShip = (isVsAI && boardOwner == 0) || game.IsGameOver;
                    Ship ship = showIntactShip ? game.Boards[boardOwner].GetShipAt(x, y) : null;

                    if (ship != null)
                    {
                        img.color = ship.IsShielded ? shieldedShipColor : shipColor;
                        sym.text = ship.IsShielded ? "◈" : "■";
                        sym.color = new Color(0.92f, 0.98f, 1f, 0.9f);
                    }
                    else if (IsInActiveSonarZone(view, x, y))
                    {
                        img.color = sonarZoneColor;
                        sym.text = "◎";
                        sym.color = new Color(0.45f, 0.95f, 1f, 0.95f);
                    }
                    else
                    {
                        img.color = unknownColor;
                    }
                    break;
            }
        }

        private bool IsInActiveSonarZone(BoardView view, int x, int y)
        {
            for (int i = 0; i < view.ActiveSonarZones.Count; i++)
            {
                if (view.ActiveSonarZones[i].Contains(x, y))
                    return true;
            }
            return false;
        }

        private void ApplyHoverPreviewOverlay()
        {
            if (hoverBoard < 0 || hoverX < 0 || hoverY < 0 || game == null || game.IsGameOver || isAiThinking)
                return;

            Image[,] targetGrid = hoverBoard == 0 ? p1Cells : p2Cells;
            int size = game.Rules.BoardSize;

            if (game.Phase == GamePhase.Placement)
            {
                if (hoverBoard != placementPlayer)
                    return;

                int shipSize = game.Rules.FleetSizes[placementShipIndex];
                bool valid = game.Boards[placementPlayer].CanPlaceShip(shipSize, hoverX, hoverY, isHorizontal);
                Color tint = valid ? previewValidColor : previewInvalidColor;

                for (int i = 0; i < shipSize; i++)
                {
                    int cx = isHorizontal ? hoverX + i : hoverX;
                    int cy = isHorizontal ? hoverY : hoverY + i;
                    if (cx >= 0 && cx < size && cy >= 0 && cy < size)
                        targetGrid[cx, cy].color = Color.Lerp(targetGrid[cx, cy].color, tint, 0.72f);
                }
                return;
            }

            if (game.Phase != GamePhase.PlayerTurn)
                return;
            if (isVsAI && game.CurrentPlayer == 1)
                return;

            int active = game.CurrentPlayer;
            int enemy = 1 - active;

            if (selectedTool == SelectedTool.Fire && hoverBoard == enemy)
            {
                bool valid = !game.Boards[enemy].IsShot(hoverX, hoverY);
                Color tint = valid ? new Color(0.45f, 0.85f, 1f, 1f) : previewInvalidColor;
                targetGrid[hoverX, hoverY].color = Color.Lerp(targetGrid[hoverX, hoverY].color, tint, 0.55f);
            }
            else if (selectedTool == SelectedTool.Sonar && hoverBoard == enemy)
            {
                int sx = Math.Min(hoverX, size - 2);
                int sy = Math.Min(hoverY, size - 2);
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        targetGrid[sx + dx, sy + dy].color = Color.Lerp(targetGrid[sx + dx, sy + dy].color, previewSonarColor, 0.65f);
            }
            else if (selectedTool == SelectedTool.HeavyAttack && hoverBoard == enemy)
            {
                int x2 = isHorizontal ? hoverX + 1 : hoverX;
                int y2 = isHorizontal ? hoverY : hoverY + 1;
                bool valid = game.Boards[enemy].IsWithinBounds(x2, y2)
                    && !game.Boards[enemy].IsShot(hoverX, hoverY)
                    && !game.Boards[enemy].IsShot(x2, y2);
                Color tint = valid ? previewHeavyColor : previewInvalidColor;

                targetGrid[hoverX, hoverY].color = Color.Lerp(targetGrid[hoverX, hoverY].color, tint, 0.70f);
                if (x2 >= 0 && x2 < size && y2 >= 0 && y2 < size)
                    targetGrid[x2, y2].color = Color.Lerp(targetGrid[x2, y2].color, tint, 0.70f);
            }
        }

        private void UpdateAbilityButtons()
        {
            if (game == null || fireBtn == null)
                return;

            bool isBattleHumanTurn = game.Phase == GamePhase.PlayerTurn && !isAiThinking && (!isVsAI || game.CurrentPlayer == 0);
            int active = isVsAI ? 0 : game.CurrentPlayer;

            SetActionButtonState(
                fireBtn, fireBtnText,
                "FIRE",
                isBattleHumanTurn,
                selectedTool == SelectedTool.Fire,
                new Color(0.22f, 0.44f, 0.68f),
                new Color(0.16f, 0.62f, 0.88f)
            );

            UpdateSingleAbilityButton(
                sonarBtn, sonarBtnText,
                AbilityType.Sonar, "SONAR 2x2", active, isBattleHumanTurn,
                selectedTool == SelectedTool.Sonar,
                new Color(0.14f, 0.46f, 0.54f),
                new Color(0.16f, 0.74f, 0.82f)
            );

            UpdateSingleAbilityButton(
                heavyBtn, heavyBtnText,
                AbilityType.HeavyAttack, "HEAVY 1x2", active, isBattleHumanTurn,
                selectedTool == SelectedTool.HeavyAttack,
                new Color(0.62f, 0.36f, 0.14f),
                new Color(0.92f, 0.54f, 0.16f)
            );

            UpdateSingleAbilityButton(
                shieldBtn, shieldBtnText,
                AbilityType.Shield, "SHIELD", active, isBattleHumanTurn,
                selectedTool == SelectedTool.Shield,
                new Color(0.18f, 0.38f, 0.66f),
                new Color(0.26f, 0.62f, 0.96f)
            );
        }

        private void UpdateSingleAbilityButton(
            Button btn,
            Text label,
            AbilityType type,
            string title,
            int playerIndex,
            bool isBattleHumanTurn,
            bool isSelected,
            Color normalColor,
            Color selectedColor)
        {
            if (!abilitiesEnabled)
            {
                SetActionButtonState(btn, label, $"{title} (OFF)", false, false, normalColor, selectedColor);
                return;
            }

            Ship owner = game.GetAbilityOwnerShip(playerIndex, type);
            bool ownerSunk = owner != null && owner.IsSunk;
            int charges = game.GetAvailableCharges(playerIndex, type);
            bool usable = isBattleHumanTurn && game.CanUseAbility(playerIndex, type);

            string text = ownerSunk ? $"{title} [LOST]" : $"{title} ({charges})";
            SetActionButtonState(btn, label, text, usable, isSelected && usable, normalColor, selectedColor);
        }

        private void SetActionButtonState(
            Button btn,
            Text label,
            string text,
            bool interactable,
            bool isSelected,
            Color normalColor,
            Color selectedColor)
        {
            btn.interactable = interactable;
            label.text = text;
            Image img = btn.GetComponent<Image>();

            if (!interactable)
            {
                img.color = new Color(0.16f, 0.20f, 0.26f, 0.75f);
                label.color = new Color(0.55f, 0.60f, 0.66f, 1f);
            }
            else if (isSelected)
            {
                img.color = selectedColor;
                label.color = Color.white;
            }
            else
            {
                img.color = normalColor;
                label.color = new Color(0.92f, 0.96f, 1f, 1f);
            }
        }

        private void UpdateFleetCards()
        {
            UpdateSideFleetPanel(0, p1CardButtons, p1CardBgs, p1CardOutlines, p1CardStatuses);
            UpdateSideFleetPanel(1, p2CardButtons, p2CardBgs, p2CardOutlines, p2CardStatuses);
        }

        private void UpdateSideFleetPanel(
            int boardOwner,
            Button[] cardButtons,
            Image[] cardBgs,
            Outline[] cardOutlines,
            Text[] cardStatuses)
        {
            if (game == null || cardBgs == null)
                return;

            Color defaultOutline = new Color(0.22f, 0.40f, 0.56f, 0.7f);
            Color shieldSelectOutline = new Color(0.32f, 0.80f, 1f, 1f);
            Color placingOutline = new Color(1f, 0.80f, 0.24f, 1f);

            List<Ship> ships = game.Boards[boardOwner].Ships;

            // Placement phase: highlight the ship currently being placed with amber/gold + arrow
            if (game.Phase == GamePhase.Placement)
            {
                for (int i = 0; i < cardBgs.Length; i++)
                {
                    cardButtons[i].interactable = false;

                    if (boardOwner == placementPlayer)
                    {
                        if (i < ships.Count)
                        {
                            cardBgs[i].color = new Color(0.10f, 0.24f, 0.24f, 0.92f);
                            cardOutlines[i].effectColor = defaultOutline;
                            cardStatuses[i].text = "PLACED";
                            cardStatuses[i].color = new Color(0.38f, 0.88f, 0.58f, 1f);
                        }
                        else if (i == placementShipIndex)
                        {
                            cardBgs[i].color = new Color(0.34f, 0.26f, 0.08f, 0.98f);
                            cardOutlines[i].effectColor = placingOutline;
                            cardStatuses[i].text = "▶ PLACING NOW";
                            cardStatuses[i].color = new Color(1f, 0.88f, 0.36f, 1f);
                        }
                        else
                        {
                            cardBgs[i].color = new Color(0.09f, 0.14f, 0.22f, 0.88f);
                            cardOutlines[i].effectColor = defaultOutline;
                            cardStatuses[i].text = "WAITING";
                            cardStatuses[i].color = new Color(0.55f, 0.65f, 0.76f, 1f);
                        }
                    }
                    else
                    {
                        cardBgs[i].color = new Color(0.09f, 0.14f, 0.22f, 0.88f);
                        cardOutlines[i].effectColor = defaultOutline;
                        cardStatuses[i].text = (i < ships.Count) ? "READY" : "WAITING";
                        cardStatuses[i].color = new Color(0.55f, 0.65f, 0.76f, 1f);
                    }
                }
                return;
            }

            bool isShieldSelectingThisOwner =
                game.Phase == GamePhase.PlayerTurn
                && !isAiThinking
                && selectedTool == SelectedTool.Shield
                && game.CurrentPlayer == boardOwner
                && (!isVsAI || boardOwner == 0);

            for (int i = 0; i < cardBgs.Length; i++)
            {
                if (i >= ships.Count)
                {
                    cardButtons[i].interactable = false;
                    continue;
                }

                Ship ship = ships[i];
                bool canShieldThisCard = isShieldSelectingThisOwner && !ship.IsSunk && !ship.IsShielded;
                cardButtons[i].interactable = canShieldThisCard;

                // Privacy rule: NEVER display damage/HP on fleet cards — only ALIVE, SHIELDED, or SUNK.
                if (ship.IsSunk)
                {
                    cardBgs[i].color = new Color(0.24f, 0.12f, 0.15f, 0.92f);
                    cardOutlines[i].effectColor = defaultOutline;
                    cardStatuses[i].text = "SUNK";
                    cardStatuses[i].color = new Color(0.96f, 0.40f, 0.40f, 1f);
                }
                else if (ship.IsShielded)
                {
                    cardBgs[i].color = new Color(0.12f, 0.26f, 0.42f, 0.95f);
                    cardOutlines[i].effectColor = shieldSelectOutline;
                    cardStatuses[i].text = "SHIELDED";
                    cardStatuses[i].color = new Color(0.42f, 0.84f, 1f, 1f);
                }
                else if (canShieldThisCard)
                {
                    cardBgs[i].color = new Color(0.14f, 0.34f, 0.56f, 0.98f);
                    cardOutlines[i].effectColor = shieldSelectOutline;
                    cardStatuses[i].text = "CLICK TO SHIELD";
                    cardStatuses[i].color = Color.white;
                }
                else
                {
                    cardBgs[i].color = new Color(0.10f, 0.22f, 0.26f, 0.92f);
                    cardOutlines[i].effectColor = defaultOutline;
                    cardStatuses[i].text = "ALIVE";
                    cardStatuses[i].color = new Color(0.38f, 0.88f, 0.58f, 1f);
                }
            }
        }

        private void ShowGameOverModal()
        {
            if (gameOverOverlay == null || game == null)
                return;

            string winnerLine = isVsAI
                ? (game.Winner == 0 ? "VICTORY! YOU DEFEATED THE AI" : $"DEFEAT — AI ({aiLabel}) WINS")
                : $"PLAYER {game.Winner + 1} WINS!";

            int[] shots = new int[2];
            int[] hits = new int[2];
            for (int i = 0; i < game.ActionHistory.Count; i++)
            {
                GameAction act = game.ActionHistory[i];
                int p = act.PlayerIndex;
                if (p < 0 || p > 1) continue;

                if (act is FireAction fa)
                {
                    shots[p]++;
                    if (fa.Result != ShotResult.Miss) hits[p]++;
                }
                else if (act is HeavyAttackAction ha)
                {
                    shots[p] += 2;
                    if (ha.FirstResult != ShotResult.Miss) hits[p]++;
                    if (ha.SecondResult != ShotResult.Miss) hits[p]++;
                }
            }

            float p0Acc = shots[0] > 0 ? (100f * hits[0] / shots[0]) : 0f;
            float p1Acc = shots[1] > 0 ? (100f * hits[1] / shots[1]) : 0f;
            int p0Alive = game.Boards[0].Ships.FindAll(s => !s.IsSunk).Count;
            int p1Alive = game.Boards[1].Ships.FindAll(s => !s.IsSunk).Count;

            string p0Name = isVsAI ? "You" : "Player 1";
            string p1Name = isVsAI ? $"AI ({aiLabel})" : "Player 2";
            string p0AccStr = p0Acc.ToString("0.0", CultureInfo.InvariantCulture);
            string p1AccStr = p1Acc.ToString("0.0", CultureInfo.InvariantCulture);

            gameOverTitleText.text = winnerLine;
            gameOverTitleText.color = (isVsAI && game.Winner == 1)
                ? new Color(0.98f, 0.42f, 0.42f, 1f)
                : new Color(0.38f, 0.92f, 0.62f, 1f);

            gameOverStatsText.text =
                $"Total Turns: {game.TurnCount}\n" +
                $"{p0Name} Accuracy: {p0AccStr}% ({hits[0]}/{shots[0]})\n" +
                $"{p1Name} Accuracy: {p1AccStr}% ({hits[1]}/{shots[1]})\n" +
                $"Surviving Ships — {p0Name}: {p0Alive}/5  |  {p1Name}: {p1Alive}/5";

            gameOverOverlay.SetActive(true);
        }

        private void HideGameOverModalToViewBoards()
        {
            if (gameOverOverlay != null)
                gameOverOverlay.SetActive(false);
        }

        // --- Status & Combat Log Formatting ---

        private string CoordToLabel(int x, int y) => $"{(char)('A' + x)}{y + 1}";

        private string FormatActionLog(GameAction action, int actorIndex)
        {
            string actor = isVsAI
                ? (actorIndex == 0 ? "You" : $"AI ({aiLabel})")
                : $"Player {actorIndex + 1}";

            if (action is FireAction fa)
                return $"{actor} fired at {CoordToLabel(fa.X, fa.Y)} → {FormatShotResult(fa.Result)}";

            if (action is SonarAction sa)
            {
                string area = $"{CoordToLabel(sa.X, sa.Y)}–{CoordToLabel(sa.X + 1, sa.Y + 1)}";
                string res = sa.ShipDetected ? "CONTACT DETECTED!" : "AREA CLEAR";
                return $"{actor} scanned {area} with Sonar → {res}";
            }

            if (action is HeavyAttackAction ha)
            {
                int x2 = ha.IsHorizontal ? ha.X + 1 : ha.X;
                int y2 = ha.IsHorizontal ? ha.Y : ha.Y + 1;
                return $"{actor} used Heavy Attack at {CoordToLabel(ha.X, ha.Y)} & {CoordToLabel(x2, y2)} → {FormatShotResult(ha.FirstResult)}, {FormatShotResult(ha.SecondResult)}";
            }

            if (action is ShieldAction sh)
            {
                string shipName = (sh.ShipIndex >= 0 && sh.ShipIndex < ShipDisplayNames.Length)
                    ? ShipDisplayNames[sh.ShipIndex]
                    : $"Size-{game.Boards[actorIndex].Ships[sh.ShipIndex].Size} ship";
                return $"{actor} activated SHIELD on {shipName}!";
            }

            return string.Empty;
        }

        private string FormatShotResult(ShotResult result)
        {
            switch (result)
            {
                case ShotResult.Hit: return "HIT!";
                case ShotResult.Sunk: return "SHIP SUNK!";
                case ShotResult.Blocked: return "BLOCKED BY SHIELD!";
                default: return "MISS";
            }
        }

        private void SetCombatLog(string message)
        {
            if (combatLogText != null)
                combatLogText.text = message;
        }

        private void UpdateBoardTitles()
        {
            if (p1TitleText != null)
                p1TitleText.text = isVsAI ? "YOUR FLEET (LEFT)" : "PLAYER 1 FLEET";

            if (p2TitleText != null)
                p2TitleText.text = isVsAI ? $"ENEMY WATERS — {aiLabel}" : "PLAYER 2 FLEET";

            if (p1FleetHeaderText != null)
                p1FleetHeaderText.text = isVsAI ? "YOUR SHIPS" : "P1 SHIPS";

            if (p2FleetHeaderText != null)
                p2FleetHeaderText.text = isVsAI ? "ENEMY SHIPS" : "P2 SHIPS";
        }

        private void UpdateStatusText()
        {
            if (statusText == null || game == null)
                return;

            if (game.Phase == GamePhase.Placement)
            {
                string shipName = placementShipIndex < ShipDisplayNames.Length
                    ? ShipDisplayNames[placementShipIndex]
                    : $"Size {game.Rules.FleetSizes[placementShipIndex]}";
                string dir = isHorizontal ? "Horizontal" : "Vertical";
                string who = isVsAI ? "DEPLOY YOUR FLEET" : $"PLAYER {placementPlayer + 1} DEPLOYMENT";
                statusText.text = $"{who}  |  Placing: {shipName}  |  {dir} (R / Right-Click)";
            }
            else if (game.Phase == GamePhase.PlayerTurn)
            {
                if (isVsAI)
                {
                    if (isAiThinking)
                    {
                        statusText.text = $"AI ({aiLabel}) IS CALCULATING...  |  Turn {game.TurnCount + 1}";
                    }
                    else
                    {
                        string toolHint = selectedTool == SelectedTool.Shield
                            ? "Click a ship card on YOUR SHIPS panel (left) to Shield"
                            : selectedTool == SelectedTool.Sonar
                                ? "Click ENEMY board to scan 2x2 area"
                                : selectedTool == SelectedTool.HeavyAttack
                                    ? $"Click ENEMY board for Heavy 1x2 ({(isHorizontal ? "Horiz" : "Vert")} — R to rotate)"
                                    : "Select target on ENEMY WATERS";
                        statusText.text = $"YOUR TURN  |  {toolHint}  |  Turn {game.TurnCount + 1}";
                    }
                }
                else
                {
                    string sidePanelName = game.CurrentPlayer == 0 ? "P1 SHIPS (left)" : "P2 SHIPS (right)";
                    string target = selectedTool == SelectedTool.Shield
                        ? $"Click a ship card on {sidePanelName}"
                        : $"Tool: {selectedTool} on {(game.CurrentPlayer == 0 ? "RIGHT BOARD" : "LEFT BOARD")}";
                    statusText.text = $"PLAYER {game.CurrentPlayer + 1}'S TURN  |  {target}  |  Turn {game.TurnCount + 1}";
                }
            }
            else
            {
                string winnerName = isVsAI
                    ? (game.Winner == 0 ? "YOU WIN!" : $"AI ({aiLabel}) WINS!")
                    : $"PLAYER {game.Winner + 1} WINS!";
                statusText.text = $"BATTLE COMPLETE — {winnerName}  |  All fleets revealed! Click VIEW RESULTS.";
            }
        }

        private void UpdateRotateButtonLabel()
        {
            if (rotateButtonText != null)
                rotateButtonText.text = isHorizontal ? "Rotate: Horiz (R)" : "Rotate: Vert (R)";
        }

        // --- Procedural uGUI Construction (1920x1080 Reference) ---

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

        private void BuildAllUI()
        {
            GameObject canvasObj = new GameObject("MastersOfWarCanvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            canvasScaler = canvasObj.AddComponent<CanvasScaler>();
            canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasScaler.referenceResolution = new Vector2(1920, 1080);
            canvasScaler.matchWidthOrHeight = 0f;

            canvasObj.AddComponent<GraphicRaycaster>();

            // Full-screen background
            GameObject bg = CreateUIObject("Background", canvasObj.transform);
            StretchFull(bg.GetComponent<RectTransform>());
            bg.AddComponent<Image>().color = bgColor;

            BuildMainMenuUI(canvasObj.transform);
            BuildGameplayUI(canvasObj.transform);
            BuildGameOverModal(canvasObj.transform);
            BuildPortraitHintBanner(canvasObj.transform);
        }

        private void BuildPortraitHintBanner(Transform parent)
        {
            portraitHintBanner = CreatePanel(
                "PortraitHintBanner",
                parent,
                Vector2.zero,
                new Vector2(1180, 72),
                new Color(0.06f, 0.14f, 0.24f, 0.94f),
                new Color(0.32f, 0.72f, 0.96f, 0.9f));

            RectTransform rect = portraitHintBanner.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 36f);

            Text hintText = CreateLabel(
                "HintText",
                portraitHintBanner.transform,
                Vector2.zero,
                new Vector2(1140, 60),
                26,
                new Color(0.84f, 0.94f, 1f, 1f),
                FontStyle.Bold);
            hintText.text = "Tip: Rotate your device to landscape for a larger view";
            hintText.raycastTarget = false;

            portraitHintBanner.SetActive(false);
        }

        private void UpdateCanvasScaling(bool force)
        {
            if (canvasScaler == null)
                return;

            int w = Screen.width;
            int h = Screen.height;
            if (!force && w == lastScreenWidth && h == lastScreenHeight)
                return;

            lastScreenWidth = w;
            lastScreenHeight = h;

            float aspect = (float)w / Mathf.Max(1, h);
            const float referenceAspect = 1920f / 1080f;

            // Match width on narrower/mobile screens so nothing clips horizontally;
            // match height on wider screens so nothing clips vertically.
            canvasScaler.matchWidthOrHeight = aspect < referenceAspect ? 0f : 1f;

            if (portraitHintBanner != null)
                portraitHintBanner.SetActive(aspect < 1.0f);
        }

        private void BuildMainMenuUI(Transform parent)
        {
            mainMenuRoot = CreateUIObject("MainMenuRoot", parent);
            StretchFull(mainMenuRoot.GetComponent<RectTransform>());

            GameObject card = CreatePanel("MenuCard", mainMenuRoot.transform, Vector2.zero, new Vector2(760, 560), panelColor, new Color(0.28f, 0.64f, 0.92f, 0.95f));

            Text title = CreateLabel("GameTitle", card.transform, new Vector2(0, 185), new Vector2(700, 74), 52, Color.white, FontStyle.Bold);
            title.text = "MASTERS OF WAR";

            Text subtitle = CreateLabel("GameSubtitle", card.transform, new Vector2(0, 126), new Vector2(640, 36), 22, new Color(0.56f, 0.84f, 0.98f), FontStyle.Normal);
            subtitle.text = "Tactical Naval Strategy";

            // Primary menu view: "1 vs 1", "1 vs AI", and "QUIT" (on non-WebGL builds)
            mainMenuButtonsGroup = CreateUIObject("MainButtonsGroup", card.transform);
            StretchFull(mainMenuButtonsGroup.GetComponent<RectTransform>());

            CreateControlButton("Btn1v1", mainMenuButtonsGroup.transform, new Vector2(0, 18), new Vector2(420, 74), "1 vs 1", new Color(0.18f, 0.44f, 0.68f), 28)
                .onClick.AddListener(StartTwoPlayerManual);

            CreateControlButton("Btn1vAI", mainMenuButtonsGroup.transform, new Vector2(0, -78), new Vector2(420, 74), "1 vs AI", new Color(0.18f, 0.56f, 0.42f), 28)
                .onClick.AddListener(ShowAiDifficultyMenu);

#if !UNITY_WEBGL || UNITY_EDITOR
            CreateControlButton("BtnQuit", mainMenuButtonsGroup.transform, new Vector2(0, -178), new Vector2(260, 52), "QUIT", new Color(0.48f, 0.18f, 0.22f), 21)
                .onClick.AddListener(QuitGame);
#endif

            // AI Difficulty sub-view (opens after clicking "1 vs AI")
            aiDifficultyGroup = CreateUIObject("AiDifficultyGroup", card.transform);
            StretchFull(aiDifficultyGroup.GetComponent<RectTransform>());

            Text diffHeader = CreateLabel("DiffHeader", aiDifficultyGroup.transform, new Vector2(0, 35), new Vector2(500, 36), 22, new Color(0.84f, 0.92f, 1f), FontStyle.Bold);
            diffHeader.text = "SELECT AI DIFFICULTY";

            CreateControlButton("DiffEasy", aiDifficultyGroup.transform, new Vector2(-215, -45), new Vector2(195, 68), "EASY\n(AI-0)", new Color(0.20f, 0.50f, 0.32f), 21)
                .onClick.AddListener(() => StartVsAiGame(new RandomAI(), "EASY (AI-0)"));

            CreateControlButton("DiffMedium", aiDifficultyGroup.transform, new Vector2(0, -45), new Vector2(195, 68), "MEDIUM\n(AI-1)", new Color(0.68f, 0.44f, 0.14f), 21)
                .onClick.AddListener(() => StartVsAiGame(new HuntTargetAI(), "MEDIUM (AI-1)"));

            CreateControlButton("DiffHard", aiDifficultyGroup.transform, new Vector2(215, -45), new Vector2(195, 68), "HARD\n(AI-2)", new Color(0.66f, 0.20f, 0.22f), 21)
                .onClick.AddListener(() => StartVsAiGame(new ProbabilityAI(), "HARD (AI-2)"));

            CreateControlButton("DiffBack", aiDifficultyGroup.transform, new Vector2(0, -155), new Vector2(220, 48), "← BACK", new Color(0.24f, 0.30f, 0.40f), 19)
                .onClick.AddListener(ShowMainMenu);

            aiDifficultyGroup.SetActive(false);
        }

        private void BuildGameplayUI(Transform parent)
        {
            gameplayRoot = CreateUIObject("GameplayRoot", parent);
            StretchFull(gameplayRoot.GetComponent<RectTransform>());

            // Top HUD bar
            CreatePanel("TopHudBar", gameplayRoot.transform, new Vector2(0, 480), new Vector2(1860, 92), panelColor, panelBorderColor);
            statusText = CreateLabel("StatusText", gameplayRoot.transform, new Vector2(0, 496), new Vector2(1800, 42), 27, Color.white, FontStyle.Bold);
            combatLogText = CreateLabel("CombatLogText", gameplayRoot.transform, new Vector2(0, 456), new Vector2(1800, 34), 20, new Color(0.56f, 0.84f, 0.98f, 1f), FontStyle.Normal);

            // Board titles
            p1TitleText = CreateLabel("P1Title", gameplayRoot.transform, new Vector2(-345, 396), new Vector2(560, 36), 23, new Color(0.75f, 0.92f, 1f), FontStyle.Bold);
            p2TitleText = CreateLabel("P2Title", gameplayRoot.transform, new Vector2(345, 396), new Vector2(560, 36), 23, new Color(1f, 0.82f, 0.72f), FontStyle.Bold);

            // Two 10x10 tactical boards with A-J / 1-10 coordinate headers
            CreateBoardWithCoordinates("Player1Board", gameplayRoot.transform, boardOwner: 0, new Vector2(-345, 72), out p1Cells, out p1Symbols);
            CreateBoardWithCoordinates("Player2Board", gameplayRoot.transform, boardOwner: 1, new Vector2(345, 72), out p2Cells, out p2Symbols);

            // Side Fleet Status Panels (Alive / Shielded / Sunk only — clickable for Shield)
            BuildSideFleetPanel("P1FleetPanel", gameplayRoot.transform, boardOwner: 0, "YOUR SHIPS", new Vector2(-795, 72),
                out p1FleetHeaderText, out p1CardButtons, out p1CardBgs, out p1CardOutlines, out p1CardStatuses);
            BuildSideFleetPanel("P2FleetPanel", gameplayRoot.transform, boardOwner: 1, "ENEMY SHIPS", new Vector2(795, 72),
                out p2FleetHeaderText, out p2CardButtons, out p2CardBgs, out p2CardOutlines, out p2CardStatuses);

            // Tactical Action Bar (Fire + 3 Abilities + Placement helpers)
            CreatePanel("ActionBarPanel", gameplayRoot.transform, new Vector2(0, -338), new Vector2(1580, 74), panelColor, panelBorderColor);

            fireBtn = CreateControlButton("FireBtn", gameplayRoot.transform, new Vector2(-635, -338), new Vector2(234, 52), "FIRE", new Color(0.22f, 0.44f, 0.68f));
            fireBtnText = fireBtn.GetComponentInChildren<Text>();
            fireBtn.onClick.AddListener(() => SelectTool(SelectedTool.Fire));

            sonarBtn = CreateControlButton("SonarBtn", gameplayRoot.transform, new Vector2(-381, -338), new Vector2(234, 52), "SONAR 2x2 (2)", new Color(0.14f, 0.46f, 0.54f));
            sonarBtnText = sonarBtn.GetComponentInChildren<Text>();
            sonarBtn.onClick.AddListener(() => SelectTool(SelectedTool.Sonar));

            heavyBtn = CreateControlButton("HeavyBtn", gameplayRoot.transform, new Vector2(-127, -338), new Vector2(234, 52), "HEAVY 1x2 (1)", new Color(0.62f, 0.36f, 0.14f));
            heavyBtnText = heavyBtn.GetComponentInChildren<Text>();
            heavyBtn.onClick.AddListener(() => SelectTool(SelectedTool.HeavyAttack));

            shieldBtn = CreateControlButton("ShieldBtn", gameplayRoot.transform, new Vector2(127, -338), new Vector2(234, 52), "SHIELD (1)", new Color(0.18f, 0.38f, 0.66f));
            shieldBtnText = shieldBtn.GetComponentInChildren<Text>();
            shieldBtn.onClick.AddListener(() => SelectTool(SelectedTool.Shield));

            Button rotateBtn = CreateControlButton("RotateBtn", gameplayRoot.transform, new Vector2(381, -338), new Vector2(234, 52), "Rotate: Horiz (R)", new Color(0.24f, 0.32f, 0.44f));
            rotateButtonText = rotateBtn.GetComponentInChildren<Text>();
            rotateBtn.onClick.AddListener(ToggleOrientation);

            Button randBtn = CreateControlButton("RandomizeBtn", gameplayRoot.transform, new Vector2(635, -338), new Vector2(234, 52), "Randomize Fleet", new Color(0.18f, 0.50f, 0.40f));
            randBtn.onClick.AddListener(RandomizeCurrentPlacementBoard);

            // Post-game "VIEW RESULTS" button (appears over action bar after match ends so boards stay open first)
            Button viewResBtn = CreateControlButton("ViewResultsBtn", gameplayRoot.transform, new Vector2(0, -338), new Vector2(360, 58), "VIEW RESULTS", new Color(0.18f, 0.62f, 0.44f), 23);
            viewResBtn.onClick.AddListener(ShowGameOverModal);
            viewResultsBtnObj = viewResBtn.gameObject;
            viewResultsBtnObj.SetActive(false);

            // Clean Bottom Bar: only Main Menu & Abilities toggle
            CreateControlButton("MainMenuBtn", gameplayRoot.transform, new Vector2(-155, -432), new Vector2(260, 50), "← Main Menu", new Color(0.22f, 0.28f, 0.38f))
                .onClick.AddListener(ShowMainMenu);

            Button abilToggleBtn = CreateControlButton("AbilitiesToggle", gameplayRoot.transform, new Vector2(155, -432), new Vector2(260, 50), "Abilities: ON", new Color(0.22f, 0.36f, 0.58f));
            abilitiesToggleText = abilToggleBtn.GetComponentInChildren<Text>();
            abilToggleBtn.onClick.AddListener(ToggleAbilitiesMode);

            gameplayRoot.SetActive(false);
        }

        private void CreateBoardWithCoordinates(
            string name,
            Transform parent,
            int boardOwner,
            Vector2 centerPos,
            out Image[,] cellImages,
            out Text[,] cellSymbols)
        {
            const int gridSize = 10;
            const float cellPx = 50f;
            const float spacing = 4f;
            const float step = cellPx + spacing;
            const float gridSpan = gridSize * cellPx + (gridSize - 1) * spacing;

            GameObject frame = CreatePanel(name + "_Frame", parent, centerPos, new Vector2(gridSpan + 64, gridSpan + 64), panelColor, panelBorderColor);

            float startX = -gridSpan / 2f + cellPx / 2f + 16f;
            float headerY = gridSpan / 2f + 14f - 12f;
            for (int x = 0; x < gridSize; x++)
            {
                Text colLbl = CreateLabel($"Col_{x}", frame.transform, new Vector2(startX + x * step, headerY), new Vector2(cellPx, 24), 17, new Color(0.62f, 0.78f, 0.92f), FontStyle.Bold);
                colLbl.text = ((char)('A' + x)).ToString();
            }

            float headerX = -gridSpan / 2f - 14f + 16f;
            float startY = gridSpan / 2f - cellPx / 2f - 14f;
            for (int y = 0; y < gridSize; y++)
            {
                Text rowLbl = CreateLabel($"Row_{y}", frame.transform, new Vector2(headerX, startY - y * step), new Vector2(28, cellPx), 17, new Color(0.62f, 0.78f, 0.92f), FontStyle.Bold);
                rowLbl.text = (y + 1).ToString();
            }

            GameObject gridObj = CreateUIObject(name + "_Grid", frame.transform);
            RectTransform gridRect = gridObj.GetComponent<RectTransform>();
            gridRect.anchoredPosition = new Vector2(16f, -14f);
            gridRect.sizeDelta = new Vector2(gridSpan, gridSpan);

            GridLayoutGroup grid = gridObj.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(cellPx, cellPx);
            grid.spacing = new Vector2(spacing, spacing);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = gridSize;
            grid.childAlignment = TextAnchor.MiddleCenter;

            cellImages = new Image[gridSize, gridSize];
            cellSymbols = new Text[gridSize, gridSize];

            for (int y = 0; y < gridSize; y++)
            {
                for (int x = 0; x < gridSize; x++)
                {
                    int cx = x;
                    int cy = y;

                    GameObject cellObj = CreateUIObject($"Cell_{cx}_{cy}", gridObj.transform);
                    Image img = cellObj.AddComponent<Image>();
                    if (roundedCellSprite != null)
                    {
                        img.sprite = roundedCellSprite;
                        img.type = Image.Type.Sliced;
                    }
                    img.color = unknownColor;

                    Button btn = cellObj.AddComponent<Button>();
                    btn.targetGraphic = img;
                    btn.transition = Selectable.Transition.None;
                    btn.onClick.AddListener(() => OnBoardCellClicked(boardOwner, cx, cy));

                    EventTrigger trigger = cellObj.AddComponent<EventTrigger>();

                    var enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                    enterEntry.callback.AddListener(_ => OnCellHoverEnter(boardOwner, cx, cy));
                    trigger.triggers.Add(enterEntry);

                    var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                    exitEntry.callback.AddListener(_ => OnCellHoverExit(boardOwner, cx, cy));
                    trigger.triggers.Add(exitEntry);

                    Text sym = CreateLabel("Sym", cellObj.transform, Vector2.zero, new Vector2(cellPx, cellPx), 26, Color.white, FontStyle.Bold);
                    sym.raycastTarget = false;

                    cellImages[cx, cy] = img;
                    cellSymbols[cx, cy] = sym;
                }
            }
        }

        private void BuildSideFleetPanel(
            string name,
            Transform parent,
            int boardOwner,
            string headerTitle,
            Vector2 centerPos,
            out Text headerText,
            out Button[] cardButtons,
            out Image[] cardBgs,
            out Outline[] cardOutlines,
            out Text[] cardStatuses)
        {
            GameObject panel = CreatePanel(name, parent, centerPos, new Vector2(250, 600), panelColor, panelBorderColor);
            headerText = CreateLabel("Header", panel.transform, new Vector2(0, 262), new Vector2(230, 36), 21, new Color(0.80f, 0.90f, 1f), FontStyle.Bold);
            headerText.text = headerTitle;

            cardButtons = new Button[5];
            cardBgs = new Image[5];
            cardOutlines = new Outline[5];
            cardStatuses = new Text[5];

            for (int i = 0; i < 5; i++)
            {
                int shipIdx = i;
                float yPos = 182f - i * 102f;
                GameObject card = CreatePanel($"ShipCard_{i}", panel.transform, new Vector2(0, yPos), new Vector2(220, 86), new Color(0.10f, 0.18f, 0.28f, 0.95f), new Color(0.22f, 0.40f, 0.56f, 0.7f));
                Image bg = card.GetComponent<Image>();
                Outline outline = card.GetComponent<Outline>();

                Button btn = card.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.interactable = false;
                btn.onClick.AddListener(() => OnShipCardClicked(boardOwner, shipIdx));

                cardButtons[i] = btn;
                cardBgs[i] = bg;
                cardOutlines[i] = outline;

                Text nameLbl = CreateLabel("Name", card.transform, new Vector2(0, 20), new Vector2(204, 28), 18, Color.white, FontStyle.Bold);
                nameLbl.text = ShipDisplayNames[i];
                nameLbl.raycastTarget = false;

                string tag = ShipAbilityTags[i];
                if (!string.IsNullOrEmpty(tag))
                {
                    Text tagLbl = CreateLabel("Tag", card.transform, new Vector2(0, -2), new Vector2(204, 22), 14, new Color(0.62f, 0.84f, 0.98f), FontStyle.Normal);
                    tagLbl.text = tag;
                    tagLbl.raycastTarget = false;
                }

                Text statusLbl = CreateLabel("Status", card.transform, new Vector2(0, -25), new Vector2(204, 24), 16, new Color(0.38f, 0.88f, 0.58f), FontStyle.Bold);
                statusLbl.text = "ALIVE";
                statusLbl.raycastTarget = false;
                cardStatuses[i] = statusLbl;
            }
        }

        private void BuildGameOverModal(Transform parent)
        {
            gameOverOverlay = CreateUIObject("GameOverOverlay", parent);
            StretchFull(gameOverOverlay.GetComponent<RectTransform>());
            gameOverOverlay.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.10f, 0.82f);

            GameObject card = CreatePanel("GameOverCard", gameOverOverlay.transform, Vector2.zero, new Vector2(760, 420), new Color(0.07f, 0.13f, 0.22f, 0.98f), new Color(0.28f, 0.64f, 0.92f, 1f));

            gameOverTitleText = CreateLabel("Title", card.transform, new Vector2(0, 128), new Vector2(700, 56), 34, Color.white, FontStyle.Bold);
            gameOverStatsText = CreateLabel("Stats", card.transform, new Vector2(0, 10), new Vector2(680, 185), 23, new Color(0.86f, 0.92f, 0.98f), FontStyle.Normal);

            CreateControlButton("ViewBoardsBtn", card.transform, new Vector2(-225, -130), new Vector2(205, 56), "VIEW BOARDS", new Color(0.22f, 0.36f, 0.54f))
                .onClick.AddListener(HideGameOverModalToViewBoards);

            CreateControlButton("PlayAgainBtn", card.transform, new Vector2(0, -130), new Vector2(215, 56), "PLAY AGAIN", new Color(0.18f, 0.56f, 0.42f))
                .onClick.AddListener(RestartCurrentMode);

            CreateControlButton("ModalMenuBtn", card.transform, new Vector2(225, -130), new Vector2(205, 56), "MAIN MENU", new Color(0.28f, 0.32f, 0.42f))
                .onClick.AddListener(ShowMainMenu);

            gameOverOverlay.SetActive(false);
        }

        // --- UI Factory Helpers ---

        private void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private Sprite CreateRoundedRectSprite(int size, int radius)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float r = Mathf.Clamp(radius, 1, size / 2 - 1);
            float half = (size - 1) * 0.5f;
            float inner = half - r;

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = Mathf.Max(0f, Mathf.Abs(y - half) - inner);
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - half) - inner);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(r - dist + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            int border = Mathf.Min(size / 2 - 1, radius + 2);
            return Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        private GameObject CreatePanel(string name, Transform parent, Vector2 position, Vector2 size, Color fill, Color border)
        {
            GameObject obj = CreateUIObject(name, parent);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image img = obj.AddComponent<Image>();
            if (roundedPanelSprite != null)
            {
                img.sprite = roundedPanelSprite;
                img.type = Image.Type.Sliced;
            }
            img.color = fill;

            Outline outline = obj.AddComponent<Outline>();
            outline.effectColor = border;
            outline.effectDistance = new Vector2(2f, -2f);

            return obj;
        }

        private Text CreateLabel(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color, FontStyle style)
        {
            GameObject obj = CreateUIObject(name, parent);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Text text = obj.AddComponent<Text>();
            text.font = uiFont;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            return text;
        }

        private Button CreateControlButton(string name, Transform parent, Vector2 position, Vector2 size, string label, Color bgColor, int fontSize = 19)
        {
            GameObject obj = CreateUIObject(name, parent);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image img = obj.AddComponent<Image>();
            if (roundedPanelSprite != null)
            {
                img.sprite = roundedPanelSprite;
                img.type = Image.Type.Sliced;
            }
            img.color = bgColor;

            Outline outline = obj.AddComponent<Outline>();
            outline.effectColor = new Color(0.55f, 0.78f, 0.96f, 0.45f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            Button btn = obj.AddComponent<Button>();
            btn.targetGraphic = img;

            Text text = CreateLabel("Label", obj.transform, Vector2.zero, size, fontSize, Color.white, FontStyle.Bold);
            text.text = label;
            text.raycastTarget = false;

            return btn;
        }
    }
}