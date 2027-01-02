using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;
using Xunit;

namespace UNBEATABLE.Tests;

public sealed partial class BmsConversionTests : IDisposable
{
    private readonly string _tempDir;

    public BmsConversionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "UnbeatableTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
