using System.Diagnostics;
using Sentry.Extensibility;

namespace SuperAutoIsland.Services;

public class SentryExceptionFilter : IExceptionFilter
{
    public bool Filter(Exception ex) => !IsFromPlugin(ex);

    private static bool IsFromPlugin(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e.Source?.Contains("SuperAutoIsland", StringComparison.OrdinalIgnoreCase) == true)
                return true;
            var frames = new StackTrace(e, false).GetFrames();
            if (frames.Any(f => f.GetMethod()?.DeclaringType?.Assembly.GetName().Name == "SuperAutoIsland") == true)
                return true;
        }

        return false;
    }
}