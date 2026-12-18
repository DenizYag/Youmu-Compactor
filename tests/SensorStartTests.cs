// Core-Temp-Start: Installationspfad kommt aus dem Programme-Ordner des Systems.
using Xunit;

namespace YoumuCompactor.Tests;

public class SensorStartTests
{
    [Fact]
    public void CoreTempPfad_haengt_am_uebergebenen_Programme_Ordner()
    {
        var pfad = Reflektion.Statisch<string>(typeof(SensorHost), "CoreTempPfad", @"D:\Programme");
        Assert.True(pfad == @"D:\Programme\Core Temp\Core Temp.exe", "Pfad weicht ab: " + pfad);
    }
}
