using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintFavouritesTests
    {
        [TestMethod]
        public void SortsFavouritesFirstKeepingOrder()
        {
            var names = new[] { "a", "B", "c", "D", "e" };
            var sorted = BlueprintFavourites.SortFirst(names, name => char.IsUpper(name[0])).ToArray();
            CollectionAssert.AreEqual(new[] { "B", "D", "a", "c", "e" }, sorted);
        }

        [TestMethod]
        public void SortWithoutFavouritesKeepsOrder()
        {
            var names = new[] { "c", "a", "b" };
            CollectionAssert.AreEqual(names, BlueprintFavourites.SortFirst(names, _ => false).ToArray());
            CollectionAssert.AreEqual(names, BlueprintFavourites.SortFirst(names, _ => true).ToArray());
            Assert.AreEqual(0, BlueprintFavourites.SortFirst<string>(null, _ => true).Count());
        }

        [TestMethod]
        public void TogglingAddsFirstAndRemovesOnly()
        {
            var added = BlueprintFavourites.Toggled(new[] { "longhouse", "mine" });
            CollectionAssert.AreEqual(new[] { "favourite", "longhouse", "mine" }, added.ToArray());
            Assert.IsTrue(BlueprintFavourites.IsFavourite(added));
            var removed = BlueprintFavourites.Toggled(added);
            CollectionAssert.AreEqual(new[] { "longhouse", "mine" }, removed.ToArray());
            Assert.IsFalse(BlueprintFavourites.IsFavourite(removed));
            CollectionAssert.AreEqual(new[] { "favourite" }, BlueprintFavourites.Toggled(null).ToArray());
        }

        [TestMethod]
        public void FavouriteSurvivesTheTagCap()
        {
            var full = Enumerable.Range(0, BlueprintUserTags.MaxTagsPerBlueprint).Select(i => "t" + i).ToList();
            var parsed = BlueprintTags.Parse(string.Join(" ", BlueprintFavourites.Toggled(full)));
            Assert.AreEqual(BlueprintUserTags.MaxTagsPerBlueprint, parsed.Count);
            Assert.IsTrue(BlueprintFavourites.IsFavourite(parsed));
        }

        [TestMethod]
        public void OnlyTheExactTagCounts()
        {
            Assert.IsFalse(BlueprintFavourites.IsFavourite(new[] { "favourites", "fav" }));
            Assert.IsFalse(BlueprintFavourites.IsFavourite(null));
        }

        [TestMethod]
        public void FilterToggleAddsAndRemovesTheToken()
        {
            Assert.AreEqual("tag:favourite", BlueprintFavourites.ToggleFilter(""));
            Assert.AreEqual("hall tag:favourite", BlueprintFavourites.ToggleFilter("  hall "));
            Assert.IsTrue(BlueprintFavourites.Filtering("hall TAG:Favourite"));
            Assert.AreEqual("hall stone", BlueprintFavourites.ToggleFilter("hall tag:favourite stone tag:favourite"));
            Assert.IsFalse(BlueprintFavourites.Filtering("tag:fav"));
        }

        [TestMethod]
        public void TokenMatchesFavouritesThroughTheFilter()
        {
            Assert.IsTrue(BlueprintFilter.Matches("Hall", new[] { "wood", "favourite" }, BlueprintFavourites.FilterToken));
            Assert.IsFalse(BlueprintFilter.Matches("Hall", new[] { "wood" }, BlueprintFavourites.FilterToken));
        }
    }
}
