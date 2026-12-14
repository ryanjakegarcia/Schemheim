using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class ShoppingListTests
    {
        private static ShoppingList.Piece Piece(string station, params (string name, int amount)[] costs) =>
            new ShoppingList.Piece(station, costs.Select(cost => new KeyValuePair<string, int>(cost.name, cost.amount)).ToList());

        private static string Text(params ShoppingList.Piece[] pieces) => ShoppingList.Text("Hall", false, pieces, null);

        [TestMethod]
        public void EmptyInputSaysNothingIsLeft()
        {
            Assert.AreEqual("Shopping list: Hall (whole blueprint)\nNothing left to build.\n", Text());
            Assert.AreEqual("Shopping list: Hall (whole blueprint)\nNothing left to build.\n", ShoppingList.Text("Hall", false, null, null));
        }

        [TestMethod]
        public void TitleNamesScopeAndFallsBackForBlankNames()
        {
            StringAssert.StartsWith(ShoppingList.Text("Hall", true, new ShoppingList.Piece[0], null), "Shopping list: Hall (shown layers)\n");
            StringAssert.StartsWith(ShoppingList.Text("  ", false, new ShoppingList.Piece[0], null), "Shopping list: blueprint (whole blueprint)\n");
            StringAssert.StartsWith(ShoppingList.Text(null, false, new ShoppingList.Piece[0], null), "Shopping list: blueprint (whole blueprint)\n");
        }

        [TestMethod]
        public void TotalsSortByAmountDescendingThenName()
        {
            string text = Text(
                Piece("$ws", ("Wood", 4), ("Stone", 2)),
                Piece("$ws", ("Wood", 4), ("Flint", 2), ("Amber", 8)));
            Assert.AreEqual(
                "Shopping list: Hall (whole blueprint)\n" +
                "Total (2 pieces)\n  8 x Amber\n  8 x Wood\n  2 x Flint\n  2 x Stone\n" +
                "\n$ws (2 pieces)\n  8 x Amber\n  8 x Wood\n  2 x Flint\n  2 x Stone\n", text);
        }

        [TestMethod]
        public void GroupsByStationWithPieceCounts()
        {
            string text = Text(
                Piece("$forge", ("Iron", 2)),
                Piece("$workbench", ("Wood", 2)),
                Piece("$workbench", ("Wood", 3)),
                Piece("$workbench", ("Wood", 1), ("Iron", 1)));
            Assert.AreEqual(
                "Shopping list: Hall (whole blueprint)\n" +
                "Total (4 pieces)\n  6 x Wood\n  3 x Iron\n" +
                "\n$workbench (3 pieces)\n  6 x Wood\n  1 x Iron\n" +
                "\n$forge (1 piece)\n  2 x Iron\n", text);
        }

        [TestMethod]
        public void StationsWithEqualPieceCountsSortByName()
        {
            string text = Text(Piece("Workbench", ("Wood", 1)), Piece("Forge", ("Iron", 1)));
            Assert.IsTrue(text.IndexOf("\nForge (1 piece)") < text.IndexOf("\nWorkbench (1 piece)"));
        }

        [TestMethod]
        public void NullAndEmptyStationsGoLastAsNoStation()
        {
            string text = Text(
                Piece(null, ("Stone", 5)),
                Piece("", ("Stone", 1)),
                Piece("$workbench", ("Wood", 1)));
            Assert.AreEqual(
                "Shopping list: Hall (whole blueprint)\n" +
                "Total (3 pieces)\n  6 x Stone\n  1 x Wood\n" +
                "\n$workbench (1 piece)\n  1 x Wood\n" +
                "\nNo station (2 pieces)\n  6 x Stone\n", text);
        }

        [TestMethod]
        public void NoStationSectionIsOmittedWhenEveryPieceHasOne()
        {
            Assert.IsFalse(Text(Piece("$workbench", ("Wood", 1))).Contains(ShoppingList.NoStation));
        }

        [TestMethod]
        public void ZeroAndNegativeAmountsAreIgnoredButPiecesStillCount()
        {
            string text = Text(
                Piece("$workbench", ("Wood", 0), ("Stone", -3), ("Resin", 2)),
                Piece(null, ("Wood", 0)),
                Piece(null, ("", 4)),
                Piece(null));
            Assert.AreEqual(
                "Shopping list: Hall (whole blueprint)\n" +
                "Total (4 pieces)\n  2 x Resin\n" +
                "\n$workbench (1 piece)\n  2 x Resin\n" +
                "\nNo station (3 pieces)\n  no materials\n", text);
        }

        [TestMethod]
        public void NullPiecesAndNullCostsAreSkippedSafely()
        {
            string text = ShoppingList.Text("Hall", false, new[] { null, new ShoppingList.Piece(null, null) }, null);
            Assert.AreEqual("Shopping list: Hall (whole blueprint)\nTotal (1 piece)\n  no materials\n\nNo station (1 piece)\n  no materials\n", text);
        }

        [TestMethod]
        public void LargeTotalsUseLongWithoutOverflow()
        {
            var pieces = Enumerable.Range(0, 3).Select(_ => Piece("$forge", ("Iron", int.MaxValue))).ToArray();
            string text = Text(pieces);
            StringAssert.Contains(text, "Total (3 pieces)\n  6442450941 x Iron\n");
        }

        [TestMethod]
        public void NumbersUseInvariantFormatting()
        {
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE") { NumberFormat = { NumberGroupSeparator = "." } };
                var pieces = Enumerable.Range(0, 1000).Select(_ => Piece("$workbench", ("Wood", 2))).ToArray();
                string text = Text(pieces);
                StringAssert.Contains(text, "Total (1000 pieces)\n  2000 x Wood\n");
            }
            finally { Thread.CurrentThread.CurrentCulture = culture; }
        }

        [TestMethod]
        public void LocalizesMaterialsAndStationsAndSortsByLocalizedName()
        {
            var names = new Dictionary<string, string>
            {
                ["$item_wood"] = "Wood",
                ["$item_stone"] = "Alpha stone",
                ["$piece_workbench"] = "Workbench",
                ["$piece_forge"] = "Forge",
            };
            string text = ShoppingList.Text("Hall", false, new[]
            {
                Piece("$piece_workbench", ("$item_wood", 3), ("$item_stone", 3)),
                Piece("$piece_forge", ("$item_wood", 1)),
                Piece("$piece_workbench", ("$item_unknown", 1)),
            }, token => names.TryGetValue(token, out var name) ? name : token);
            Assert.AreEqual(
                "Shopping list: Hall (whole blueprint)\n" +
                "Total (3 pieces)\n  4 x Wood\n  3 x Alpha stone\n  1 x $item_unknown\n" +
                "\nWorkbench (2 pieces)\n  3 x Alpha stone\n  3 x Wood\n  1 x $item_unknown\n" +
                "\nForge (1 piece)\n  1 x Wood\n", text);
        }

        [TestMethod]
        public void LocalizerReturningNullFallsBackToToken()
        {
            StringAssert.Contains(ShoppingList.Text("Hall", false, new[] { Piece("$ws", ("$wood", 1)) }, _ => null), "\n$ws (1 piece)\n  1 x $wood\n");
        }

        [TestMethod]
        public void SameMaterialAcrossPiecesAndWithinOnePieceIsSummed()
        {
            StringAssert.Contains(Text(Piece(null, ("Wood", 2), ("Wood", 3)), Piece(null, ("Wood", 5))), "Total (2 pieces)\n  10 x Wood\n");
        }
    }
}
