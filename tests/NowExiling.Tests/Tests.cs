using NowExiling;
using Xunit;

public class Tests
{
    private const string Head = "2026/12/23 11:44:31 22200234 3ef23181 [INFO Client 14548] ";

    private static readonly DateTime Time = new(2026, 12, 23, 11, 44, 31);

    [Fact]
    public void Parses_level_up() => Assert.Equal(
        new LogEvent(Time, "MyMonk", "Acolyte of Chayula", 46),
        LogParser.Parse(Head + ": MyMonk (Acolyte of Chayula) is now level 46"));

    [Fact]
    public void Parses_death() => Assert.Equal(
        new LogEvent(Time, "MyMonk"), LogParser.Parse(Head + ": MyMonk has been slain."));

    [Theory]
    [InlineData("#Troll: Fake (Witch) is now level 99")]
    [InlineData("@From Troll: : Fake (Witch) is now level 99")]
    [InlineData("Troll: : Fake has been slain.")]
    public void Ignores_chat(string text) => Assert.Null(LogParser.Parse(Head + text));

    [Fact]
    public void Party_members_do_not_replace_own_character()
    {
        var t = new CharacterTracker();
        t.Apply(new(Time, "Me", "Witch", 10));
        t.Select("Me");
        t.Apply(new(Time, "Friend", "Ranger", 20));
        Assert.Equal("Me", t.Current);
    }

    [Fact]
    public void Death_of_unknown_name_is_ignored()
    {
        var t = new CharacterTracker();
        t.Apply(new(Time, "Stranger"));
        Assert.Empty(t.Characters);
    }

    [Fact]
    public void Reading_the_log_again_does_not_count_deaths_twice()
    {
        var t = new CharacterTracker();
        for (var start = 0; start < 2; start++)
        {
            t.Apply(new(Time, "Me", "Witch", 10));
            t.Apply(new(Time.AddMinutes(1), "Me"));
            t.Apply(new(Time.AddMinutes(2), "Me"));
        }
        Assert.Equal(2, t.Characters.Single().Deaths);
    }

    private const string Generating = "2026/12/23 11:44:31 22200234 2caa1679 [DEBUG Client 14548] Generating level ";

    [Theory]
    [InlineData("Akt 1: Hunting Grounds", Generating + "10 area \"G1_11\" with seed 1", Head + "[SCENE] Set Source [Act 1]", Head + "[SCENE] Set Source [Hunting Grounds]")]
    [InlineData("Akt 6: Lioneye's Watch", Generating + "45 area \"2_6_town\" with seed 1", Head + ": You have entered Lioneye's Watch.")]
    [InlineData("Map: Strand (Level 79)", Generating + "79 area \"MapWorldsStrand\" with seed 1", Head + "[SCENE] Set Source [Strand]")]
    [InlineData("Map (Level 79)", Generating + "79 area \"MapWorldsStrand\" with seed 1", Head + "[SCENE] Set Source [(null)]")]
    [InlineData("Celestial Hideout", Generating + "60 area \"HideoutCelestial\" with seed 1", Head + "[SCENE] Set Source [Celestial Hideout]")]
    [InlineData("Lioneye's Watch", Generating + "79 area \"MapWorldsStrand\" with seed 1", Head + "[SCENE] Set Source [Strand]", Head + "[SCENE] Set Source [Lioneye's Watch]")]
    [InlineData(null, Generating + "10 area \"G1_11\" with seed 1", "2026/12/23 12:00:00 ***** LOG FILE OPENING *****")]
    [InlineData(null, Head + "#Troll: : You have entered Fake.", Head + "Troll: [SCENE] Set Source [Fake]")]
    public void Describes_the_area(string? expected, params string[] lines)
    {
        var area = new AreaTracker();
        foreach (var line in lines) area.Apply(line);
        Assert.Equal(expected, area.Describe());
    }

    [Fact]
    public void Presence_shows_area_and_deaths()
    {
        var text = Presence.Describe(true, "", new Character { Name = "MyMonk", Class = "Witch", Level = 46, Deaths = 1 }, "Akt 3: Jungle Ruins", true);
        Assert.Equal("MyMonk · Level 46 · 1 Tod", text.Details);
        Assert.Equal("Witch · Akt 3: Jungle Ruins", text.State);
    }

    [Theory]
    [InlineData("v0.4.0", "NowExiling.exe", "sha256:ab", true)]
    [InlineData("v0.3.0", "NowExiling.exe", "sha256:ab", false)]
    [InlineData("v0.4.0", "other.zip", "sha256:ab", false)]
    [InlineData("v0.4.0", "NowExiling.exe", null, false)]
    [InlineData("nightly", "NowExiling.exe", "sha256:ab", false)]
    public void Accepts_only_newer_releases_with_checksum(string tag, string asset, string? digest, bool accepted)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            tag_name = tag, assets = new[] { new { name = asset, digest, browser_download_url = "https://example.com/a" } },
        });
        Assert.Equal(accepted ? new Release(new(0, 4, 0), "https://example.com/a", "ab") : null,
            Updater.Parse(json, new(0, 3, 0, 0)));
    }

    [Fact]
    public void Update_replaces_the_program_only_with_matching_checksum()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string exe = Path.Combine(folder.FullName, "a.exe"), download = exe + ".new";
            File.WriteAllText(exe, "old");
            File.WriteAllText(download, "new");
            Assert.Throws<InvalidDataException>(() => Updater.Replace(exe, download, "00"));
            Assert.Equal("old", File.ReadAllText(exe));

            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("new"u8));
            Updater.Replace(exe, download, hash.ToLowerInvariant());
            Assert.Equal("new", File.ReadAllText(exe));
            Assert.Equal("old", File.ReadAllText(exe + ".old"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Discord_counts_as_closed_only_after_it_ran_and_stayed_away()
    {
        var w = new DiscordWatcher();
        var start = new DateTime(2026, 1, 1);
        Assert.False(w.IsClosed(false, start));
        Assert.False(w.IsClosed(false, start + DiscordWatcher.Grace));
        Assert.False(w.IsClosed(true, start));
        Assert.False(w.IsClosed(false, start + DiscordWatcher.Grace / 2));
        Assert.True(w.IsClosed(false, start + DiscordWatcher.Grace));
    }

    [Fact]
    public void Presence_puts_character_first_and_account_on_the_image() => Assert.Equal(
        new PresenceText("MyMonk · Level 46", "Acolyte of Chayula", "poe2", "Path of Exile 2 · Name#1234"),
        Presence.Describe(true, "Name#1234", new Character { Name = "MyMonk", Class = "Acolyte of Chayula", Level = 46 }));

    [Fact]
    public void Presence_without_character_names_the_game() => Assert.Equal(
        new PresenceText("Path of Exile", "Charakter noch unbekannt", "poe1", "Path of Exile"),
        Presence.Describe(false, "", null));

    [Theory]
    [InlineData(" https://poe.ninja/some/character ", "https://poe.ninja/some/character")]
    [InlineData("http://poe.ninja/some/character", null)]
    [InlineData("https://poe.ninja.example.com/character", null)]
    [InlineData("https://poe.ninja/", null)]
    [InlineData("MyMonk", null)]
    public void Accepts_only_poe_ninja_links(string text, string? expected) =>
        Assert.Equal(expected, PoeNinja.ParseLink(text));

    [Fact]
    public void Presence_carries_the_character_link()
    {
        var text = Presence.Describe(true, "", new Character { Name = "MyMonk", Class = "Witch", ProfileUrl = "https://poe.ninja/some/character" });
        Assert.Equal("Witch · poe.ninja ↗", text.State);
        Assert.Equal("https://poe.ninja/some/character", text.Link);
    }

    [Theory]
    [InlineData("1841885510", "1841885510")]
    [InlineData("Bug Report ID: #1841885510\r\n", "1841885510")]
    [InlineData("3,697,625,389", "3697625389")]
    [InlineData("3.697.625.389", "3697625389")]
    [InlineData("bug report reference number : 167 388 645", "167388645")]
    [InlineData("Item Class: Bows\nRarity: Rare\n12345", null)]
    [InlineData("~price 5 divine", null)]
    [InlineData("12345678901", null)]
    public void Finds_bug_id(string text, string? expected) => Assert.Equal(expected, BugReport.ParseId(text));

    [Fact]
    public void Forum_url_carries_the_report() => Assert.Equal(
        "https://www.pathofexile.com/forum/new-thread/2214#bugid=123456&sys=CPU%3A%20A%2BB%0ARAM%3A%2032%20GB"
        + "&img=https%3A%2F%2Fi.ibb.co%2Fabc%2Fa.png&failed=1",
        BugReport.ForumUrl(true, "123456", "CPU: A+B\nRAM: 32 GB", ["https://i.ibb.co/abc/a.png"], 1));

    [Fact]
    public void Reads_upload_response() => Assert.Equal(
        ("https://i.ibb.co/abc/a.png", "https://ibb.co/x/y"),
        Screenshots.ParseResponse("""{"data":{"url":"https:\/\/i.ibb.co\/abc\/a.png","delete_url":"https://ibb.co/x/y"},"success":true}"""));

    [Fact]
    public void Finds_only_recent_images()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var now = DateTime.UtcNow;
            void Add(string name, double minutesAgo)
            {
                var path = Path.Combine(folder.FullName, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
                File.SetLastWriteTimeUtc(path, now.AddMinutes(-minutesAgo));
            }
            Add("old.png", 10);
            Add("config.ini", 1);
            Add("Screenshots/b.PNG", 1);
            Add("Screenshots/a.jpg", 2);
            Assert.Equal(["a.jpg", "b.PNG"], Screenshots.FindRecent(folder.FullName, now).Select(f => f.Name));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Tail_returns_only_complete_new_lines()
    {
        var path = Path.GetTempFileName();
        try
        {
            var tail = new LogTail(path);
            File.WriteAllText(path, "one\r\ntw");
            Assert.Equal(["one"], tail.ReadNewLines());
            File.AppendAllText(path, "o\n");
            Assert.Equal(["two"], tail.ReadNewLines());
        }
        finally { File.Delete(path); }
    }
}
