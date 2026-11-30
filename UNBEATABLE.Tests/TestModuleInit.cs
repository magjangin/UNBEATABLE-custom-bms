using System.Runtime.CompilerServices;
using System.Text;

namespace UNBEATABLE.Tests;

internal static class TestModuleInit
{
    [ModuleInitializer]
    internal static void Init()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }
}
