// Zugriff auf rein rechnende, aber private Methoden der App (Paket 08 zieht sie später in eigene Klassen).
using System.Reflection;

namespace YoumuCompactor.Tests;

static class Reflektion
{
    const BindingFlags Alle = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static T Statisch<T>(Type typ, string name, params object[] argumente)
    {
        var m = typ.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingMethodException(typ.Name, name);
        return (T)m.Invoke(null, argumente);
    }

    public static T Feld<T>(object o, string name) => (T)(o.GetType().GetField(name, Alle) ?? throw new MissingFieldException(o.GetType().Name, name)).GetValue(o);
    public static void SetzeFeld(object o, string name, object wert) => (o.GetType().GetField(name, Alle) ?? throw new MissingFieldException(o.GetType().Name, name)).SetValue(o, wert);
    public static void Aufrufen(object o, string name) => (o.GetType().GetMethod(name, Alle) ?? throw new MissingMethodException(o.GetType().Name, name)).Invoke(o, null);

    /// Setzt die gelernten Zeiten der Schätzung auf eine leere Tabelle (sonst läse der Test die echte timings.json des Nutzers).
    public static Dictionary<string, double> LeereZeiten()
    {
        var d = new Dictionary<string, double>();
        typeof(ScanView).GetField("timings", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, d);
        return d;
    }
}
