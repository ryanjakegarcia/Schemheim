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

        private static ShoppingList.Piece At(int layer, string station, params (string name, int amount)[] costs) =>
            new ShoppingList.Piece(station, costs.Select(cost => new KeyValuePair<string, int>(cost.name, cost.amount)).ToList(), layer);

        // Pieces at these origin heights, layered and numbered as the Build tab does.
        private static (BlueprintLayers layers, ShoppingList.Piece[] pieces) Layered(params (float y, string name, int amount)[] pieces)
        {
            var layers = new BlueprintLayers(pieces.Select(piece => piece.y));
            return (layers, pieces.Select(piece => At(layers.OrdinalOf(piece.y), "$ws", (piece.name, piece.amount))).ToArray());
        }

        [TestMethod]
        public void LayersAreListedBottomToTopAfterTheStations()
        {
            var (layers, pieces) = Layered((4.5f, "Thatch", 6), (0.2f, "Wood", 2), (2.1f, "Wood", 3), (0.9f, "Stone", 5));
            string text = ShoppingList.Text("Hall", false, pieces, null, layers.RangeOf);
            Assert.AreEqual(
                "Shopping list: Hall (whole blueprint)\n" +
                "Total (4 pieces)\n  6 x Thatch\n  5 x Stone\n  5 x Wood\n" +
                "\n$ws (4 pieces)\n  6 x Thatch\n  5 x Stone\n  5 x Wood\n" +
                "\nBy layer\n" +
                "Layer 1 (0.0–2.0 m, 2 pieces)\n  5 x Stone\n  2 x Wood\n" +
                "Layer 2 (2.0–4.0 m, 1 piece)\n  3 x Wood\n" +
                "Layer 3 (4.0–6.0 m, 1 piece)\n  6 x Thatch\n", text);
        }

        [TestMethod]
        public void LayersWithNothingLeftAreOmittedButKeepTheirNumbers()
        {
            // Layer 2 (2-4 m) is fully built, so only its finished pieces are absent from the input.
            var layers = new BlueprintLayers(new[] { 0f, 3f, 5f });
            var pieces = new[] { At(layers.OrdinalOf(0f), null, ("Wood", 1)), At(layers.OrdinalOf(5f), null, ("Iron", 2)) };
            string text = ShoppingList.Text("Hall", false, pieces, null, layers.RangeOf);
            StringAssert.EndsWith(text, "\nBy layer\nLayer 1 (0.0–2.0 m, 1 piece)\n  1 x Wood\nLayer 3 (4.0–6.0 m, 1 piece)\n  2 x Iron\n");
            Assert.IsFalse(text.Contains("Layer 2"));
            CollectionAssert.AreEqual(new[] { 1, 3 }, ShoppingList.Layers(pieces, layers.RangeOf, null).Select(layer => layer.Layer).ToArray());
        }

        [TestMethod]
        public void OneLayerOrNoLayerDataKeepsTheListUnchanged()
        {
            var plain = new[] { Piece("$ws", ("Wood", 2)), Piece(null, ("Stone", 1)) };
            string expected = ShoppingList.Text("Hall", false, plain, null);
            var oneLayer = new[] { At(1, "$ws", ("Wood", 2)), At(1, null, ("Stone", 1)) };
            Assert.AreEqual(expected, ShoppingList.Text("Hall", false, oneLayer, null, layer => "0.0–2.0 m"));
            Assert.AreEqual(expected, ShoppingList.Text("Hall", false, plain, null, layer => "0.0–2.0 m"));
            Assert.IsFalse(expected.Contains(ShoppingList.ByLayer));
        }

        [TestMethod]
        public void PiecesOnABoundaryBelongToTheLayerAboveLikeTheBuildTab()
        {
            var (layers, pieces) = Layered((0f, "Wood", 1), (2f, "Stone", 1), (1.999f, "Resin", 1), (-0.5f, "Flint", 1));
            string text = ShoppingList.Text("Hall", false, pieces, null, layers.RangeOf);
            StringAssert.Contains(text, "\nBy layer\n" +
                "Layer 1 (-2.0–0.0 m, 1 piece)\n  1 x Flint\n" +
                "Layer 2 (0.0–2.0 m, 2 pieces)\n  1 x Resin\n  1 x Wood\n" +
                "Layer 3 (2.0–4.0 m, 1 piece)\n  1 x Stone\n");
            Assert.AreEqual(3, layers.OrdinalOf(2f));
            Assert.AreEqual(2, layers.OrdinalOf(0f));
        }

        [TestMethod]
        public void RangesFollowTheLayerHeight()
        {
            var layers = new BlueprintLayers(new[] { 0f, 1.5f, 3.2f });
            Assert.IsTrue(layers.SetHeight(1.5f));
            Assert.AreEqual("0.0–1.5 m", layers.RangeOf(1));
            Assert.AreEqual("1.5–3.0 m", layers.RangeOf(2));
            Assert.AreEqual("3.0–4.5 m", layers.RangeOf(3));
            Assert.IsNull(layers.RangeOf(0));
            Assert.IsNull(layers.RangeOf(4));
        }

        [TestMethod]
        public void ShownLayersScopeListsOnlyShownLayersWithTheirBuildTabNumbers()
        {
            var heights = new[] { 0.5f, 2.5f, 4.5f, 6.5f };
            var layers = new BlueprintLayers(heights);
            layers.SetMode(LayerMode.Range);
            layers.Move(1);
            Assert.IsTrue(layers.MoveEnd(1));
            Assert.AreEqual("Layers 2-3/4", layers.Describe());
            var pieces = heights.Where(layers.Contains).Select(y => At(layers.OrdinalOf(y), null, ("Wood", (int)y + 1))).ToArray();
            string text = ShoppingList.Text("Hall", true, pieces, null, layers.RangeOf);
            StringAssert.StartsWith(text, "Shopping list: Hall (shown layers)\nTotal (2 pieces)\n  8 x Wood\n");
            StringAssert.EndsWith(text, "\nBy layer\nLayer 2 (2.0–4.0 m, 1 piece)\n  3 x Wood\nLayer 3 (4.0–6.0 m, 1 piece)\n  5 x Wood\n");

            layers.SetMode(LayerMode.Single);
            pieces = heights.Where(layers.Contains).Select(y => At(layers.OrdinalOf(y), null, ("Wood", 1))).ToArray();
            Assert.IsFalse(ShoppingList.Text("Hall", true, pieces, null, layers.RangeOf).Contains(ShoppingList.ByLayer));
        }

        [TestMethod]
        public void LayerNumbersAndRangesUseInvariantFormatting()
        {
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE") { NumberFormat = { NumberGroupSeparator = "." } };
                var layers = new BlueprintLayers(new[] { 0f, 2.5f });
                Assert.IsTrue(layers.SetHeight(2.5f));
                var pieces = Enumerable.Range(0, 1000).Select(_ => At(1, null, ("Wood", 2)))
                    .Append(At(layers.OrdinalOf(2.5f), null, ("Stone", 1))).ToArray();
                string text = ShoppingList.Text("Hall", false, pieces, null, layers.RangeOf);
                StringAssert.Contains(text, "\nLayer 1 (0.0–2.5 m, 1000 pieces)\n  2000 x Wood\nLayer 2 (2.5–5.0 m, 1 piece)\n  1 x Stone\n");
            }
            finally { Thread.CurrentThread.CurrentCulture = culture; }
        }

        [TestMethod]
        public void LayerTotalsAreLocalizedAndSkipPiecesWithoutALayer()
        {
            var layers = ShoppingList.Layers(new[] { At(2, null, ("$wood", 3)), At(0, null, ("$wood", 9)), null, At(-4, null, ("$wood", 1)) },
                null, token => token == "$wood" ? "Wood" : null);
            Assert.AreEqual(1, layers.Count);
            Assert.AreEqual(2, layers[0].Layer);
            Assert.IsNull(layers[0].Range);
            Assert.AreEqual(1, layers[0].Pieces);
            Assert.AreEqual("Wood", layers[0].Materials[0].Key);
            Assert.AreEqual(3L, layers[0].Materials[0].Value);
            Assert.AreEqual("Shopping list: Hall (whole blueprint)\nTotal (2 pieces)\n  3 x a\n\nNo station (2 pieces)\n  3 x a\n\nBy layer\n" +
                "Layer 1 (1 piece)\n  1 x a\nLayer 2 (1 piece)\n  2 x a\n",
                ShoppingList.Text("Hall", false, new[] { At(2, null, ("a", 2)), At(1, null, ("a", 1)) }, null));
        }
    }
}
