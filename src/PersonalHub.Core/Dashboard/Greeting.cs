namespace PersonalHub.Core.Dashboard;

public static class Greeting
{
    public static string For(TimeOnly time) => time.Hour switch
    {
        >= 5 and < 12 => "Good morning",
        >= 12 and < 17 => "Good afternoon",
        _ => "Good evening",
    };
}
