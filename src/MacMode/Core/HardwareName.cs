using System.Text.RegularExpressions;

namespace MacMode.Core;

/// <summary>"Dell Inc." + "XPS 15 9530" → "Dell XPS 15 9530"</summary>
public static class HardwareName
{
    public static string Join(string maker, string model)
    {
        maker = Regex.Replace(maker, @"\b(Computer Inc|Inc|Corporation|Corp|Co\.,? ?Ltd|Ltd|Technology|GmbH)\b\.?|,", " ", RegexOptions.IgnoreCase);
        maker = Regex.Replace(maker, @"\s+", " ").Trim(' ', '.');
        model = model.Trim();
        return maker.Length == 0 || model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? model : $"{maker} {model}";
    }
}
