using System;
using System.IO;
using System.Reflection;
using ReCam;

internal static class Program
{
    private static int count;
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new Exception(message);
        count++;
    }

    private static void VerifyLayout(string path)
    {
        var assembly = Assembly.ReflectionOnlyLoadFrom(Path.GetFullPath(path));
        var fields = new CloudProbe.Binding(assembly);
        Check(fields.Entries.IsStatic && fields.Entries.FieldType.GetGenericArguments()[0].FullName == "UnityEngine.Camera", "camera dictionary");
        Check(fields.Views.FieldType.GetGenericArguments()[0].FullName == "ReAtmo.RenderCore.PlanetView", "per-camera views");
        Check(fields.Volumes.FieldType.GetGenericArguments()[0].FullName == fields.StormLayer.FieldType.FullName, "volume matching");
        Check(fields.SampledLayer.FieldType.FullName == fields.StormLayer.FieldType.FullName, "weather owner");
        Check(fields.Sample.ReturnType.FullName == "UnityEngine.Vector4" && fields.Sample.GetParameters().Length == 1 &&
            fields.Sample.GetParameters()[0].ParameterType.FullName == "UnityEngine.Vector3", "sample signature");
        Check(fields.CanSample.ReturnType.FullName == "System.Boolean" && fields.CanSample.GetParameters().Length == 1 &&
            fields.CanSample.GetParameters()[0].ParameterType.FullName == "UnityEngine.Vector3", "weather validity signature");
        Check(fields.Frame.FieldType.FullName == "System.Int32", "view timestamp");
        Check(fields.WorldToBody.FieldType.FullName == "UnityEngine.Matrix4x4", "body rotation");
        Check(fields.Position.FieldType.FullName == "UnityEngine.Vector3", "eye position");
        Check(fields.Cirrus.FieldType.FullName == "System.Boolean", "ice flag");
        Check(fields.ChartExtent > 0 && CloudProbe.InBounds(0, 0, fields.ChartExtent), "centre of weather chart");
        Check(!CloudProbe.InBounds(fields.ChartExtent, 0, fields.ChartExtent) &&
            !CloudProbe.InBounds(0, -fields.ChartExtent - .01f, fields.ChartExtent), "chart boundary");
        foreach (var field in new[] { fields.ChartCentre, fields.ChartEast, fields.ChartNorth })
            Check(field.FieldType.FullName == "UnityEngine.Vector3", field.Name);
        foreach (var field in new[] { fields.Motion, fields.Wind, fields.Lens, fields.Weather })
            Check(field.FieldType.FullName == "UnityEngine.Vector4", field.Name);
        foreach (var field in new[] { fields.Units, fields.Radius, fields.Weight, fields.Moisture, fields.Frozen,
            fields.Bottom, fields.Thickness, fields.MinTop, fields.Density })
            Check(field.FieldType.FullName == "System.Single", field.Name);
        Console.WriteLine("Read-only schema check passed: " + assembly.FullName);
    }

    private static float Contact(float altitude, float depth, float wet = 0, float rain = 0) =>
        CloudProbe.Contact(altitude, 1.5f, 3.5f, .35f, depth, 1, 0, wet, rain);

    private static void Main(string[] args)
    {
        string ksp = args.Length > 0 ? args[0] : @"E:\SteamLibrary\steamapps\common\Kerbal Space Program";
        string managed = Path.Combine(ksp, "KSP_x64_Data", "Managed");
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += (sender, e) =>
        {
            string path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.ReflectionOnlyLoadFrom(path) : Assembly.ReflectionOnlyLoad(e.Name);
        };
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        string installed=Path.Combine(ksp, "GameData", "ReAtmo", "Plugins", "ReAtmo.dll");
        if(File.Exists(installed)) VerifyLayout(installed);
        else Console.WriteLine("SKIP optional ReAtmo cloud integration (DLL not installed)");
        for (int i = 1; i < args.Length; ++i) VerifyLayout(args[i]);
        Check(CloudProbe.Fresh(30, 29) && CloudProbe.Fresh(30, 30), "camera ordering");
        Check(!CloudProbe.Fresh(30, 28) && !CloudProbe.Fresh(30, 31) && !CloudProbe.Fresh(0, -1), "stale view");
        Check(Contact(3, 1) > .99f, "solid core");
        Check(Contact(4, .1f) == 0, "thin cloud low top");
        Check(Contact(3, 1, .5f) == 0 && Contact(3, 1, .1f) < Contact(3, 1), "existing water");
        Check(Contact(3, 1, 0, 1) < Contact(3, 1), "rain damping");
        Check(Contact(float.NaN, 1) == 0 && Contact(3, float.PositiveInfinity) == 0, "invalid chart");
        Check(CloudProbe.Contact(3, 1.5f, 0, .3f, 1, 1, 0, 0, 0) == 0, "empty layer");
        for (int i = -100; i <= 800; ++i)
        {
            float alt = i * .01f;
            float previous = 0;
            for (int j = 0; j <= 100; ++j)
            {
                float signal = Contact(alt, j * .01f);
                Check(signal >= previous - .00001f && signal <= 1, "monotone bounded response");
                if (alt <= 1.5f || alt >= 5 || j == 0) Check(signal == 0, "outside cloud layer");
                previous = signal;
            }
        }
        Console.WriteLine("Weather checks passed: " + count);
    }
}
