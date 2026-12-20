using NUnit.Framework;
using SkylineSquabble.App;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The credits screen's list (stories 030 and 132): the helicopter model is someone else's work
    /// under a licence that asks for its name, its author and the licence to be shown.
    /// </summary>
    public class CreditsListTests
    {
        const string Studio = "Test Studio";
        const string HelicopterTitle = "Low Poly Helicopter";
        const string HelicopterAuthor = "antonmoek";
        const string HelicopterLicence = "CC BY 4.0";
        const float Half = 0.5f;

        [Test]
        public void Rows_TheHelicopterModel_NamesItsTitleAuthorAndLicence()
        {
            // Arrange
            (string Label, string Value)[] rows = CreditsList.Rows(Studio);

            // Act
            string found = null;
            foreach ((string Label, string Value) row in rows)
            {
                if (row.Value.Contains(HelicopterAuthor))
                {
                    found = row.Value;
                }
            }

            // Assert
            Assert.IsNotNull(found, "no row names " + HelicopterAuthor);
            StringAssert.Contains(HelicopterTitle, found);
            StringAssert.Contains(HelicopterLicence, found);
        }

        [Test]
        public void Rows_EveryRow_SaysWhatItIsAndWhoMadeIt()
        {
            // Arrange and act
            (string Label, string Value)[] rows = CreditsList.Rows(Studio);

            // Assert
            foreach ((string Label, string Value) row in rows)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.Label), "a row has no label");
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.Value), "the row \"" + row.Label + "\" names nobody");
            }
        }

        [Test]
        public void RowY_TheLastRow_StaysAboveTheNoticeLine()
        {
            // Arrange
            int last = CreditsList.Rows(Studio).Length - 1;

            // Act
            float rowBottom = CreditsList.RowY(last) - (CreditsList.RowHigh * Half);
            float noticeTop = CreditsList.NoticeY + (CreditsList.NoticeHigh * Half);

            // Assert
            Assert.GreaterOrEqual(rowBottom, noticeTop, "the last row's box reaches into the notice line");
        }
    }
}
