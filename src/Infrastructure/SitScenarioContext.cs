public class SitScenarioContext
{
    public int CurrentVariantId { get; set; }

    public int CurrentCustomerId { get; set; }

    public SitScenarioContext()
    {
        var rnd = new Random();
        CurrentVariantId = rnd.Next(100000, 999999);
        CurrentCustomerId = rnd.Next(100000, 999999);
    }

    public string ReplaceTokens(string input)
    {
        return input.Replace("$CurrentVariantId$", CurrentVariantId.ToString())
                    .Replace("$CurrentCustomerId$", CurrentCustomerId.ToString());
    }
}
