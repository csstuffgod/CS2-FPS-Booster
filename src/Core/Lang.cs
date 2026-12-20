namespace FramePilot;

public static class Lang
{
    public static bool English { get; set; }
    public static string T(string ru, string en) => English ? en : ru;
}
