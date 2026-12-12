namespace SwitchHandover.Desktop;

/// <summary>Which kind of build this is. Local lab betas never check the public update feed.</summary>
public static class BuildChannel
{
#if LOCAL_BETA
    public const bool IsLocalBeta = true;
#else
    public const bool IsLocalBeta = false;
#endif
}
