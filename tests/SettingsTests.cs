using WhoDidThat.Core;
using Xunit;

public class SettingsTests : IDisposable
{
    readonly string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
    public void Dispose() => File.Delete(file);
    static readonly Incident I = new() { Time = new(2026, 12, 31, 10, 0, 0, DateTimeKind.Utc), App = "Updater" };

    [Fact] public void Two_writers_keep_each_others_changes()
    {
        UserSettings.Edit(file, s => s.Language = "ar"); UserSettings.Edit(file, s => s.Changes.Add(new() { Kind = ChangeKind.TaskOff, Target = @"\Up" }));
        var s = UserSettings.Load(file); Assert.Equal("ar", s.Language); Assert.Equal(@"\Up", Assert.Single(s.Changes).Target);
    }
    [Theory] [InlineData("{ broken")] [InlineData("null")] [InlineData("{\"Ignored\":null,\"KeepDays\":-5}")]
    public void Damaged_file_still_works(string text) { File.WriteAllText(file, text); var s = UserSettings.Load(file); Assert.False(s.Hides(I)); Assert.InRange(s.KeepDays, 1, 90); }
    [Fact] public void Ignored_wrong_and_cleared_are_hidden()
    {
        Assert.True(new UserSettings { Ignored = ["updater"] }.Hides(I)); Assert.True(new UserSettings { Wrong = [UserSettings.Key(I)] }.Hides(I));
        Assert.True(new UserSettings { ClearedBefore = I.Time.AddSeconds(1) }.Hides(I)); Assert.False(new UserSettings { ClearedBefore = I.Time }.Hides(I));
    }
    [Fact] public void Test_folder_never_touches_the_real_place()
    {
        var p = new Place(["--data", Path.GetTempPath()]); Assert.StartsWith(Path.GetTempPath(), p.Settings, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(new Place([]).Name, p.Name); Assert.Contains("ProgramData", new Place([]).Folder);
    }
}
