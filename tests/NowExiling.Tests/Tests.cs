using NowExiling;
using Xunit;

public class Tests
{
    private const string Head = "2026/12/23 11:44:31 22200234 3ef23181 [INFO Client 14548] ";

    [Fact]
    public void Parses_level_up() => Assert.Equal(
        new LogEvent("MyMonk", "Acolyte of Chayula", 46),
        LogParser.Parse(Head + ": MyMonk (Acolyte of Chayula) is now level 46"));

    [Fact]
    public void Parses_death() => Assert.Equal(
        new LogEvent("MyMonk", null, null), LogParser.Parse(Head + ": MyMonk has been slain."));

    [Theory]
    [InlineData("#Troll: Fake (Witch) is now level 99")]
    [InlineData("@From Troll: : Fake (Witch) is now level 99")]
    [InlineData("Troll: : Fake has been slain.")]
    public void Ignores_chat(string text) => Assert.Null(LogParser.Parse(Head + text));

    [Fact]
    public void Party_members_do_not_replace_own_character()
    {
        var t = new CharacterTracker();
        t.Apply(new("Me", "Witch", 10));
        t.Select("Me");
        t.Apply(new("Friend", "Ranger", 20));
        Assert.Equal("Me", t.Current);
    }

    [Fact]
    public void Death_of_unknown_name_is_ignored()
    {
        var t = new CharacterTracker();
        t.Apply(new("Stranger", null, null));
        Assert.Empty(t.Characters);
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
