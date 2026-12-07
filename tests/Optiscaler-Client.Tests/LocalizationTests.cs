// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// App.axaml.cs loads a single language dictionary at a time, so a missing key renders as
/// empty text instead of falling back to English. Keep every Strings.*.axaml in sync.
/// </summary>
public class LocalizationTests
{
    private static string LanguageDirectory => Path.Combine(AppContext.BaseDirectory, "Languages");

    private static string EnglishFile => Path.Combine(LanguageDirectory, "Strings.en.axaml");

    private static IReadOnlyList<string> LanguageFiles()
        => Directory.GetFiles(LanguageDirectory, "Strings.*.axaml")
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public void AllLanguagesUseTheSameKeysAsEnglish()
    {
        var files = LanguageFiles();
        Assert.Equal(14, files.Count);

        var englishKeys = ReadEntries(EnglishFile).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        foreach (var file in files.Where(file => !string.Equals(file, EnglishFile, StringComparison.Ordinal)))
        {
            var keys = ReadEntries(file).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
            var language = LanguageName(file);

            var missing = englishKeys.Except(keys, StringComparer.Ordinal).OrderBy(key => key).ToArray();
            var extra = keys.Except(englishKeys, StringComparer.Ordinal).OrderBy(key => key).ToArray();

            Assert.True(missing.Length == 0, $"{language} is missing keys: {string.Join(", ", missing)}");
            Assert.True(extra.Length == 0, $"{language} has obsolete keys: {string.Join(", ", extra)}");
        }
    }

    [Fact]
    public void NoLanguageHasDuplicateKeys()
    {
        foreach (var file in LanguageFiles())
        {
            var duplicates = ReadEntries(file)
                .GroupBy(entry => entry.Key, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToArray();

            Assert.True(duplicates.Length == 0,
                $"{LanguageName(file)} has duplicate keys: {string.Join(", ", duplicates)}");
        }
    }

    [Fact]
    public void NoLanguageHasEmptyTranslations()
    {
        foreach (var file in LanguageFiles())
        {
            var empty = ReadEntries(file)
                .Where(entry => string.IsNullOrWhiteSpace(entry.Value))
                .Select(entry => entry.Key)
                .ToArray();

            Assert.True(empty.Length == 0,
                $"{LanguageName(file)} has empty values: {string.Join(", ", empty)}");
        }
    }

    [Fact]
    public void FormatPlaceholdersMatchEnglish()
    {
        var english = ReadEntries(EnglishFile)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

        foreach (var file in LanguageFiles().Where(file => !string.Equals(file, EnglishFile, StringComparison.Ordinal)))
        {
            var language = LanguageName(file);
            foreach (var entry in ReadEntries(file))
            {
                if (!english.TryGetValue(entry.Key, out var expected))
                    continue; // reported by AllLanguagesUseTheSameKeysAsEnglish

                var expectedPlaceholders = Placeholders(expected);
                var actualPlaceholders = Placeholders(entry.Value);
                Assert.True(expectedPlaceholders.SequenceEqual(actualPlaceholders),
                    $"{language}/{entry.Key} placeholders differ from English: " +
                    $"[{string.Join(", ", expectedPlaceholders)}] vs [{string.Join(", ", actualPlaceholders)}]");
            }
        }
    }

    private static string[] Placeholders(string value)
        => Regex.Matches(value, @"\{\d+\}")
            .Select(match => match.Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(placeholder => placeholder, StringComparer.Ordinal)
            .ToArray();

    private static string LanguageName(string file)
        => Path.GetFileNameWithoutExtension(file)["Strings.".Length..];

    private static List<(string Key, string Value)> ReadEntries(string path)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var document = XDocument.Load(path);

        return document.Descendants()
            .Where(element => element.Attribute(x + "Key") is not null)
            .Select(element => (Key: element.Attribute(x + "Key")!.Value, Value: element.Value))
            .ToList();
    }
}
