namespace MovieApp.Application.Services.InviteCodes;

public static class InviteCodeFormat
{
    /// <summary>"ABCD2345" reads easier and survives being typed as "ABCD-2345".</summary>
    public static string Display(string code) =>
        code.Length == 8 ? $"{code[..4]}-{code[4..]}" : code;
}
