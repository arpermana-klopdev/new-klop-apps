namespace KLOP.Platform.Application;

public sealed class PlatformFeatureUnavailableException() :
    Exception("This feature is not available with the selected database provider.");
