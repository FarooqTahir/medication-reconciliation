using MedRec.Api.Reconciliation;

namespace MedRec.Tests;

public class DrugTextTests
{
    [Theory]
    [InlineData("Losartan Potassium 50 MG Oral Tablet", "losartan", 50)]
    [InlineData("lisinopril 20mg tablet", "lisinopril", 20)]
    [InlineData("24 HR Metformin hydrochloride 500 MG Extended Release Oral Tablet", "metformin", 500)]
    [InlineData("Levothyroxine Sodium 0.088 MG Oral Tablet", "levothyroxine", 0.088)]
    [InlineData("cyanocobalamin 1000 mcg tablet", "cyanocobalamin", 1)]
    public void Reads_ingredient_and_strength_in_mg(string text, string ingredient, double mg)
    {
        var product = DrugText.Parse(text);

        Assert.Equal(ingredient, product.Ingredient);
        Assert.Equal((decimal)mg, product.StrengthMg);
    }

    [Fact]
    public void Detects_extended_release_in_either_spelling()
    {
        Assert.True(DrugText.Parse("metformin 1000 mg ER tablet").ExtendedRelease);
        Assert.True(DrugText.Parse("Metformin 500 MG Extended Release Oral Tablet").ExtendedRelease);
        Assert.False(DrugText.Parse("Metformin 500 MG Oral Tablet").ExtendedRelease);
    }

    [Fact]
    public void Keeps_the_name_when_there_is_no_strength()
    {
        var product = DrugText.Parse("Fish oil");

        Assert.Equal("fish oil", product.Ingredient);
        Assert.Null(product.StrengthMg);
    }
}
