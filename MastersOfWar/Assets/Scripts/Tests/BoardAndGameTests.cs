using System;
using NUnit.Framework;
using MastersOfWar.Core;

namespace MastersOfWar.Tests
{
    public class BoardAndGameTests
    {
        [Test]
        public void OutOfBoundsPlacement_IsRejected()
        {
            var board = new Board(10);

            Assert.IsFalse(board.TryPlaceShip(4, x: 8, y: 0, isHorizontal: true));
            Assert.IsFalse(board.TryPlaceShip(3, x: 0, y: 8, isHorizontal: false));
            Assert.IsFalse(board.TryPlaceShip(2, x: -1, y: 0, isHorizontal: true));
            Assert.AreEqual(0, board.Ships.Count);
        }

        [Test]
        public void OverlappingPlacement_IsRejected()
        {
            var board = new Board(10);

            Assert.IsTrue(board.TryPlaceShip(4, x: 2, y: 2, isHorizontal: true));   // (2,2)-(5,2)
            Assert.IsFalse(board.TryPlaceShip(3, x: 4, y: 1, isHorizontal: false)); // overlaps at (4,2)
            Assert.AreEqual(1, board.Ships.Count);
        }

        [Test]
        public void ShootingSameCellTwice_ThrowsException()
        {
            var board = new Board(10);

            Assert.AreEqual(ShotResult.Miss, board.FireAt(3, 3));
            Assert.Throws<InvalidOperationException>(() => board.FireAt(3, 3));
        }

        [Test]
        public void FinalHit_SinksShip()
        {
            var board = new Board(10);
            board.TryPlaceShip(2, x: 0, y: 0, isHorizontal: true); // (0,0)-(1,0)

            Assert.AreEqual(ShotResult.Hit, board.FireAt(0, 0));
            Assert.AreEqual(ShotResult.Sunk, board.FireAt(1, 0));
            Assert.IsTrue(board.AreAllShipsSunk);
        }

        [Test]
        public void Shield_BlocksOneHit_AndCellRemainsTargetable()
        {
            var board = new Board(10);
            var ship = new Ship(3, x: 4, y: 4, isHorizontal: false) { IsShielded = true };
            board.Ships.Add(ship);

            Assert.AreEqual(ShotResult.Blocked, board.FireAt(4, 5));
            Assert.IsFalse(ship.IsShielded);
            Assert.AreEqual(ShotResult.Hit, board.FireAt(4, 5));
        }

        [Test]
        public void ApplyingAction_SwitchesTurnCorrectly()
        {
            var game = new Game(GameRules.Classic(), startingPlayer: 0);
            game.Boards[0].TryPlaceShip(2, 0, 0, true);
            game.Boards[1].TryPlaceShip(2, 0, 0, true);
            game.StartBattle();

            Assert.AreEqual(0, game.CurrentPlayer);
            game.Apply(new FireAction(9, 9)); // Player 0 misses
            Assert.AreEqual(1, game.CurrentPlayer);
            game.Apply(new FireAction(9, 9)); // Player 1 misses
            Assert.AreEqual(0, game.CurrentPlayer);
            Assert.AreEqual(2, game.ActionHistory.Count);
        }

        [Test]
        public void SinkingLastShip_EndsGameAndSetsWinner()
        {
            var game = new Game(GameRules.Classic(), startingPlayer: 0);
            game.Boards[0].TryPlaceShip(2, 0, 0, true);
            game.Boards[1].TryPlaceShip(2, 0, 0, true);
            game.StartBattle();

            game.Apply(new FireAction(0, 0)); // P0 hits P1's ship
            game.Apply(new FireAction(9, 9)); // P1 misses
            game.Apply(new FireAction(1, 0)); // P0 sinks P1's last ship

            Assert.IsTrue(game.IsGameOver);
            Assert.AreEqual(GamePhase.GameOver, game.Phase);
            Assert.AreEqual(0, game.Winner);
            Assert.AreEqual(CellState.Sunk, game.GetView(0)[0, 0]);
            Assert.AreEqual(CellState.Sunk, game.GetView(0)[1, 0]);
        }

        [Test]
        public void Rng_SameSeed_ProducesIdenticalSequence()
        {
            var rngA = new Rng(1_000_000UL);
            var rngB = new Rng(1_000_000UL);

            for (int i = 0; i < 50; i++)
            {
                Assert.AreEqual(rngA.NextUlong(), rngB.NextUlong());
            }
        }
    }
}