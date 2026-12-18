#nullable enable
using SihyuPOSPayroll.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SihyuPOSPayroll.Services;

public sealed record ItemMatchResult(
    InventoryItem? MatchedItem,
    double Confidence,
    string SuggestedCleanName,
    string MatchReason);

/// <summary>
/// Normalized and fuzzy matcher for mapping abbreviated receipt item names
/// to existing store inventory SKUs while strictly guarding size and variant
/// discriminators (e.g. color, flavor, pack size).
/// </summary>
public static class InventoryItemMatcher
{
    private const double MatchThreshold = 0.68;

    private static readonly Regex SizeRegex = new(
        @"(?i)(?<num>\d+(?:\.\d+)?)\s*(?<unit>kg|kgs|g|gms|grams|gram|mg|ml|l|ltr|ltrs|oz|pcs|pc|pack|packs)\b\.?",
        RegexOptions.Compiled);

    private static readonly Regex NonAlphaNumSpaceRegex = new(
        @"[^a-z0-9\s]",
        RegexOptions.Compiled);

    private static readonly Regex MultiSpaceRegex = new(
        @"\s+",
        RegexOptions.Compiled);

    // Known standalone abbreviations & concatenated segments -> clean display expansion
    private static readonly Dictionary<string, string> CleanTokenExpansions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mng"] = "Mang",
        ["jn"] = "Juan",
        ["mngjn"] = "Mang Juan",
        ["blu"] = "Blue",
        ["blue"] = "Blue",
        ["grn"] = "Green",
        ["green"] = "Green",
        ["rd"] = "Red",
        ["red"] = "Red",
        ["ylw"] = "Yellow",
        ["yellow"] = "Yellow",
        ["wht"] = "White",
        ["white"] = "White",
        ["blk"] = "Black",
        ["blck"] = "Black",
        ["black"] = "Black",
        ["orng"] = "Orange",
        ["orange"] = "Orange",
        ["pnk"] = "Pink",
        ["pink"] = "Pink",
        ["prpl"] = "Purple",
        ["purple"] = "Purple",
        ["gld"] = "Gold",
        ["gold"] = "Gold",
        ["orig"] = "Original",
        ["org"] = "Original",
        ["original"] = "Original",
        ["spcy"] = "Spicy",
        ["spicy"] = "Spicy",
        ["ht"] = "Hot",
        ["hot"] = "Hot",
        ["chlmns"] = "Chilimansi",
        ["chilimansi"] = "Chilimansi",
        ["clmns"] = "Calamansi",
        ["klmns"] = "Kalamansi",
        ["calamansi"] = "Calamansi",
        ["kalamansi"] = "Kalamansi",
        ["swt"] = "Sweet",
        ["sweet"] = "Sweet",
        ["chse"] = "Cheese",
        ["chs"] = "Cheese",
        ["cheese"] = "Cheese",
        ["bbq"] = "BBQ",
        ["barbecue"] = "BBQ",
        ["chkn"] = "Chicken",
        ["chk"] = "Chicken",
        ["chicken"] = "Chicken",
        ["bf"] = "Beef",
        ["beef"] = "Beef",
        ["prk"] = "Pork",
        ["pork"] = "Pork",
        ["adb"] = "Adobo",
        ["sltd"] = "Salted",
        ["grlc"] = "Garlic",
        ["vngr"] = "Vinegar",
        ["choc"] = "Chocolate",
        ["choco"] = "Choco",
        ["vnla"] = "Vanilla",
        ["strwbry"] = "Strawberry",
        ["mcha"] = "Mocha",
        ["clsc"] = "Classic",
        ["reg"] = "Regular",
        ["xtra"] = "Extra",
        ["xl"] = "XL",
        ["sm"] = "Small",
        ["med"] = "Medium",
        ["lg"] = "Large",
        ["zr"] = "Zero",
        ["zero"] = "Zero",
        ["lt"] = "Lite",
        ["lite"] = "Lite",
        ["light"] = "Light",
        ["cndnsd"] = "Condensed",
        ["evap"] = "Evaporated",
        ["pln"] = "Plain",
        ["pncit"] = "Pancit",
        ["cntn"] = "Canton",
        ["mgc"] = "Magic",
        ["srp"] = "Sarap",
        ["br"] = "Bear",
        ["brnd"] = "Brand",
        ["mlk"] = "Milk",
        ["slvr"] = "Silver",
        ["swn"] = "Swan",
        ["sce"] = "Sauce",
        ["srdns"] = "Sardines",
        ["crnd"] = "Corned",
        ["pwdr"] = "Powder",
        ["blssm"] = "Blossom",
        ["coke"] = "Coca-Cola",
        ["lm"] = "Lucky Me",
        ["mm"] = "Magic",
        ["sch"] = "Sachet",
        ["btl"] = "Bottle",
        ["pk"] = "Pack",
    };

    // Canonical variant groups: any mismatch between receipt and candidate variants rejects the match.
    private static readonly Dictionary<string, string> VariantCanonicalMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["blue"] = "blue", ["blu"] = "blue",
        ["green"] = "green", ["grn"] = "green",
        ["red"] = "red", ["rd"] = "red",
        ["yellow"] = "yellow", ["ylw"] = "yellow",
        ["white"] = "white", ["wht"] = "white",
        ["black"] = "black", ["blk"] = "black", ["blck"] = "black",
        ["orange"] = "orange", ["orng"] = "orange",
        ["pink"] = "pink", ["pnk"] = "pink",
        ["purple"] = "purple", ["prpl"] = "purple", ["violet"] = "purple",
        ["gold"] = "gold", ["gld"] = "gold",
        ["original"] = "original", ["orig"] = "original", ["org"] = "original",
        ["spicy"] = "spicy", ["spcy"] = "spicy",
        ["hot"] = "hot", ["ht"] = "hot",
        ["chilimansi"] = "chilimansi", ["chlmns"] = "chilimansi",
        ["calamansi"] = "calamansi", ["kalamansi"] = "calamansi", ["clmns"] = "calamansi", ["klmns"] = "calamansi",
        ["sweet"] = "sweet", ["swt"] = "sweet",
        ["cheese"] = "cheese", ["chse"] = "cheese", ["chs"] = "cheese",
        ["barbecue"] = "barbecue", ["bbq"] = "barbecue",
        ["chicken"] = "chicken", ["chkn"] = "chicken", ["chk"] = "chicken",
        ["beef"] = "beef", ["bf"] = "beef",
        ["pork"] = "pork", ["prk"] = "pork",
        ["adobo"] = "adobo", ["adb"] = "adobo",
        ["salted"] = "salted", ["sltd"] = "salted", ["salt"] = "salted",
        ["garlic"] = "garlic", ["grlc"] = "garlic",
        ["vinegar"] = "vinegar", ["vngr"] = "vinegar",
        ["chocolate"] = "chocolate", ["choco"] = "chocolate", ["choc"] = "chocolate",
        ["vanilla"] = "vanilla", ["vnla"] = "vanilla",
        ["strawberry"] = "strawberry", ["strwbry"] = "strawberry",
        ["mocha"] = "mocha", ["mcha"] = "mocha",
        ["classic"] = "classic", ["clsc"] = "classic",
        ["regular"] = "regular", ["reg"] = "regular",
        ["zero"] = "zero", ["zr"] = "zero",
        ["light"] = "light", ["lite"] = "light", ["lt"] = "light",
        ["condensed"] = "condensed", ["cndnsd"] = "condensed",
        ["evaporated"] = "evaporated", ["evap"] = "evaporated",
        ["plain"] = "plain", ["pln"] = "plain",
        ["mild"] = "mild", ["mld"] = "mild",
    };

    // Suffixes/segments long enough (>=3 chars) to safely split out of concatenated tokens like "mngjnblue" or "mngjngrn"
    private static readonly string[] ConcatSplitTokens = CleanTokenExpansions.Keys
        .Where(k => k.Length >= 3)
        .OrderByDescending(k => k.Length)
        .ToArray();

    public static ItemMatchResult Match(
        string rawReceiptName,
        string? aiCleanName,
        IReadOnlyList<InventoryItem> storeInventory)
    {
        var suggestedClean = SuggestCleanName(rawReceiptName, aiCleanName);
        if (storeInventory.Count == 0 || (string.IsNullOrWhiteSpace(rawReceiptName) && string.IsNullOrWhiteSpace(aiCleanName)))
            return new ItemMatchResult(null, 0, suggestedClean, "No existing match");

        var queries = new List<string>();
        if (!string.IsNullOrWhiteSpace(rawReceiptName)) queries.Add(rawReceiptName);
        if (!string.IsNullOrWhiteSpace(aiCleanName) &&
            !string.Equals(aiCleanName.Trim(), rawReceiptName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            queries.Add(aiCleanName);
        }

        InventoryItem? bestItem = null;
        double bestScore = 0;

        foreach (var item in storeInventory)
        {
            if (string.IsNullOrWhiteSpace(item.ProductName)) continue;
            var candidate = ParseNormalized(item.ProductName);

            foreach (var q in queries)
            {
                var query = ParseNormalized(q);
                var score = ScorePair(query, candidate);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestItem = item;
                }
            }
        }

        if (bestItem != null && bestScore >= MatchThreshold)
        {
            return new ItemMatchResult(
                bestItem,
                bestScore,
                bestItem.ProductName,
                $"Matched ({bestScore:P0})");
        }

        return new ItemMatchResult(null, bestScore, suggestedClean, "Unmatched — create new");
    }

    public static string SuggestCleanName(string rawReceiptName, string? aiCleanName = null)
    {
        var source = !string.IsNullOrWhiteSpace(aiCleanName) ? aiCleanName! : rawReceiptName;
        if (string.IsNullOrWhiteSpace(source)) return string.Empty;

        var parsed = ParseNormalized(source);
        var parts = new List<string>();
        foreach (var token in parsed.ExpandedTokens)
        {
            if (CleanTokenExpansions.TryGetValue(token, out var expanded))
                parts.Add(expanded);
            else
                parts.Add(ToTitleWord(token));
        }

        foreach (var size in parsed.DisplaySizes)
            parts.Add(size);

        var cleaned = MultiSpaceRegex.Replace(string.Join(" ", parts), " ").Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? source.Trim() : cleaned;
    }

    private static double ScorePair(NormalizedName query, NormalizedName candidate)
    {
        if (query.FullNormalized == candidate.FullNormalized)
            return 1.0;

        // 1. Strict size guard: if both specify size(s), canonical sizes must match.
        if (query.CanonicalSizes.Count > 0 && candidate.CanonicalSizes.Count > 0)
        {
            if (!query.CanonicalSizes.SetEquals(candidate.CanonicalSizes))
                return 0.0;
        }

        // 2. Strict variant/flavor/color guard:
        //    If either side specifies a variant (e.g. blue vs green, chicken vs beef, zero vs regular),
        //    both sides must have the exact same variant set.
        if (query.Variants.Count > 0 || candidate.Variants.Count > 0)
        {
            if (!query.Variants.SetEquals(candidate.Variants))
                return 0.0;
        }

        // 3. Base brand/product name similarity (sizes stripped)
        var qCompact = query.CompactBase;
        var cCompact = candidate.CompactBase;
        if (qCompact.Length == 0 || cCompact.Length == 0)
            return 0.0;

        double compactScore = 0.0;
        if (qCompact == cCompact)
        {
            compactScore = 1.0;
        }
        else
        {
            double subseqScore = ScoreOrderedAbbrevSubsequence(query, candidate);
            double tokenScore = ScoreTokenAlignment(query.CanonicalTokens, candidate.CanonicalTokens);
            double jaroScore = JaroWinkler(qCompact, cCompact);
            compactScore = Math.Max(subseqScore, Math.Max(tokenScore, jaroScore * 0.85));
        }

        if (compactScore < 0.55)
            return 0.0;

        double sizeBonus = 0.0;
        if (query.CanonicalSizes.Count > 0 && candidate.CanonicalSizes.Count > 0 &&
            query.CanonicalSizes.SetEquals(candidate.CanonicalSizes))
        {
            sizeBonus = 0.12;
        }
        else if (query.CanonicalSizes.Count != candidate.CanonicalSizes.Count)
        {
            // One side specifies size and the other doesn't: slight penalty
            sizeBonus = -0.10;
        }

        return Math.Clamp(compactScore + sizeBonus, 0.0, 1.0);
    }

    /// <summary>
    /// Checks whether the compact receipt string (e.g. "mngjnblue") is an ordered
    /// consonant/letter subsequence of the candidate compact string ("mangjuanblue")
    /// and rewards hitting the initial letters of each candidate word.
    /// </summary>
    private static double ScoreOrderedAbbrevSubsequence(NormalizedName query, NormalizedName candidate)
    {
        var q = query.CompactBase;
        var c = candidate.CompactBase;
        if (q.Length < 3 || q.Length > c.Length) return 0.0;

        // Track candidate word-start indices inside c
        var wordStarts = new HashSet<int>();
        int pos = 0;
        foreach (var word in candidate.CanonicalTokens)
        {
            if (word.Length == 0) continue;
            wordStarts.Add(pos);
            pos += word.Length;
        }

        int qi = 0;
        int matchedWordStarts = 0;
        var matchedWordFlags = new bool[candidate.CanonicalTokens.Count];
        var wordRanges = new List<(int Start, int End)>();
        int cursor = 0;
        foreach (var word in candidate.CanonicalTokens)
        {
            wordRanges.Add((cursor, cursor + word.Length));
            cursor += word.Length;
        }

        for (int ci = 0; ci < c.Length && qi < q.Length; ci++)
        {
            if (c[ci] == q[qi])
            {
                if (wordStarts.Contains(ci))
                    matchedWordStarts++;

                for (int w = 0; w < wordRanges.Count; w++)
                {
                    if (ci >= wordRanges[w].Start && ci < wordRanges[w].End)
                    {
                        matchedWordFlags[w] = true;
                        break;
                    }
                }
                qi++;
            }
        }

        if (qi != q.Length) return 0.0;

        int wordsCovered = matchedWordFlags.Count(x => x);
        double wordCoverage = candidate.CanonicalTokens.Count == 0
            ? 0
            : (double)wordsCovered / candidate.CanonicalTokens.Count;
        double startCoverage = candidate.CanonicalTokens.Count == 0
            ? 0
            : (double)matchedWordStarts / candidate.CanonicalTokens.Count;
        double lengthRatio = (double)q.Length / c.Length;

        if (wordCoverage < 0.85) return 0.0;

        return Math.Clamp(0.45 * wordCoverage + 0.30 * startCoverage + 0.25 * Math.Min(1.0, lengthRatio * 1.35), 0.0, 0.98);
    }

    private static double ScoreTokenAlignment(IReadOnlyList<string> queryTokens, IReadOnlyList<string> candidateTokens)
    {
        if (queryTokens.Count == 0 || candidateTokens.Count == 0) return 0.0;

        double total = 0.0;
        int matchedCount = 0;
        var used = new bool[candidateTokens.Count];

        foreach (var qt in queryTokens)
        {
            double best = 0.0;
            int bestIdx = -1;

            for (int i = 0; i < candidateTokens.Count; i++)
            {
                if (used[i]) continue;
                double sim = ScoreSingleToken(qt, candidateTokens[i]);
                if (sim > best)
                {
                    best = sim;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0 && best >= 0.65)
            {
                used[bestIdx] = true;
                total += best;
                matchedCount++;
            }
        }

        if (matchedCount == 0) return 0.0;
        int denom = Math.Max(queryTokens.Count, candidateTokens.Count);
        return total / denom;
    }

    private static double ScoreSingleToken(string a, string b)
    {
        if (a == b) return 1.0;

        // Ordered subsequence inside a single word (e.g. "mng" -> "mang", "jn" -> "juan")
        if (a.Length >= 2 && a.Length < b.Length && a[0] == b[0] && IsSubsequence(a, b))
        {
            return 0.78 + 0.18 * ((double)a.Length / b.Length);
        }
        if (b.Length >= 2 && b.Length < a.Length && b[0] == a[0] && IsSubsequence(b, a))
        {
            return 0.78 + 0.18 * ((double)b.Length / a.Length);
        }

        return JaroWinkler(a, b);
    }

    private static bool IsSubsequence(string shorter, string longer)
    {
        int si = 0;
        for (int li = 0; li < longer.Length && si < shorter.Length; li++)
        {
            if (shorter[si] == longer[li]) si++;
        }
        return si == shorter.Length;
    }

    private static NormalizedName ParseNormalized(string input)
    {
        var lower = input.Trim().ToLowerInvariant();
        var canonicalSizes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var displaySizes = new List<string>();

        var withoutSizes = SizeRegex.Replace(lower, match =>
        {
            var numStr = match.Groups["num"].Value;
            var unit = match.Groups["unit"].Value.ToLowerInvariant();
            if (decimal.TryParse(numStr, NumberStyles.Number, CultureInfo.InvariantCulture, out var num))
            {
                var normUnit = unit switch
                {
                    "kgs" => "kg",
                    "gms" or "grams" or "gram" => "g",
                    "ltr" or "ltrs" => "l",
                    "packs" => "pack",
                    "pc" => "pcs",
                    _ => unit
                };

                var dispNum = num == Math.Truncate(num)
                    ? ((long)num).ToString(CultureInfo.InvariantCulture)
                    : num.ToString("0.##", CultureInfo.InvariantCulture);
                var dispUnit = normUnit == "l" ? "L" : normUnit;
                displaySizes.Add($"{dispNum}{dispUnit}");

                // Canonicalize kg->g and l->ml so 1kg == 1000g and 1L == 1000ml
                var (canonNum, canonUnit) = normUnit switch
                {
                    "kg" => (num * 1000m, "g"),
                    "l" => (num * 1000m, "ml"),
                    _ => (num, normUnit)
                };
                var canonNumStr = canonNum == Math.Truncate(canonNum)
                    ? ((long)canonNum).ToString(CultureInfo.InvariantCulture)
                    : canonNum.ToString("0.##", CultureInfo.InvariantCulture);
                canonicalSizes.Add($"{canonNumStr}{canonUnit}");
            }
            return " ";
        });

        var cleanText = NonAlphaNumSpaceRegex.Replace(withoutSizes, " ");
        var rawTokens = MultiSpaceRegex.Replace(cleanText, " ")
            .Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var expandedTokens = new List<string>();
        foreach (var raw in rawTokens)
            SegmentToken(raw, expandedTokens);

        var canonicalTokens = new List<string>();
        var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in expandedTokens)
        {
            if (VariantCanonicalMap.TryGetValue(t, out var canonVariant))
                variants.Add(canonVariant);

            if (CleanTokenExpansions.TryGetValue(t, out var expanded))
            {
                foreach (var sub in expanded.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var normSub = NonAlphaNumSpaceRegex.Replace(sub, "");
                    if (!string.IsNullOrEmpty(normSub))
                    {
                        canonicalTokens.Add(normSub);
                        if (VariantCanonicalMap.TryGetValue(normSub, out var subVariant))
                            variants.Add(subVariant);
                    }
                }
            }
            else
            {
                canonicalTokens.Add(t);
            }
        }

        var compactBase = string.Concat(canonicalTokens);
        var fullNorm = $"{compactBase}|{string.Join(",", canonicalSizes.OrderBy(s => s))}";

        return new NormalizedName(
            fullNorm,
            compactBase,
            expandedTokens,
            canonicalTokens,
            canonicalSizes,
            displaySizes,
            variants);
    }

    private static void SegmentToken(string token, List<string> output)
    {
        if (string.IsNullOrEmpty(token)) return;
        if (CleanTokenExpansions.ContainsKey(token) || token.Length <= 4)
        {
            output.Add(token);
            return;
        }

        // Peel known concatenated segments (prefix or suffix) of length >= 3, e.g. "mngjnblue" -> "mng", "jn", "blue"
        foreach (var known in ConcatSplitTokens)
        {
            if (token.Length <= known.Length + 1) continue;

            if (token.StartsWith(known, StringComparison.Ordinal))
            {
                output.Add(known);
                SegmentToken(token[known.Length..], output);
                return;
            }

            if (token.EndsWith(known, StringComparison.Ordinal))
            {
                SegmentToken(token[..^known.Length], output);
                output.Add(known);
                return;
            }
        }

        output.Add(token);
    }

    private static string ToTitleWord(string token)
    {
        if (string.IsNullOrEmpty(token)) return token;
        if (token.Length == 1) return token.ToUpperInvariant();
        return char.ToUpperInvariant(token[0]) + token[1..];
    }

    private static double JaroWinkler(string s1, string s2)
    {
        if (s1 == s2) return 1.0;
        int len1 = s1.Length, len2 = s2.Length;
        if (len1 == 0 || len2 == 0) return 0.0;

        int matchDistance = Math.Max(0, Math.Max(len1, len2) / 2 - 1);
        var s1Matches = new bool[len1];
        var s2Matches = new bool[len2];
        int matches = 0;

        for (int i = 0; i < len1; i++)
        {
            int start = Math.Max(0, i - matchDistance);
            int end = Math.Min(i + matchDistance + 1, len2);
            for (int j = start; j < end; j++)
            {
                if (s2Matches[j] || s1[i] != s2[j]) continue;
                s1Matches[i] = true;
                s2Matches[j] = true;
                matches++;
                break;
            }
        }

        if (matches == 0) return 0.0;

        double transpositions = 0;
        int k = 0;
        for (int i = 0; i < len1; i++)
        {
            if (!s1Matches[i]) continue;
            while (!s2Matches[k]) k++;
            if (s1[i] != s2[k]) transpositions++;
            k++;
        }

        double m = matches;
        double jaro = (m / len1 + m / len2 + (m - transpositions / 2.0) / m) / 3.0;
        int prefix = 0;
        for (int i = 0; i < Math.Min(4, Math.Min(len1, len2)); i++)
        {
            if (s1[i] == s2[i]) prefix++;
            else break;
        }
        return jaro + prefix * 0.1 * (1.0 - jaro);
    }

    private sealed record NormalizedName(
        string FullNormalized,
        string CompactBase,
        IReadOnlyList<string> ExpandedTokens,
        IReadOnlyList<string> CanonicalTokens,
        HashSet<string> CanonicalSizes,
        IReadOnlyList<string> DisplaySizes,
        HashSet<string> Variants);
}
