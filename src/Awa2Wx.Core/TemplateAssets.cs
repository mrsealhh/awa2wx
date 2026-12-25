using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace Awa2Wx.Core;

internal static class TemplateAssets
{
    public static string Read(string name)
    {
        string resource = "Awa2Wx.Templates." + name;
        Stream? stream = typeof(TemplateAssets).Assembly.GetManifestResourceStream(resource);
        if (stream == null)
        {
            throw new CompileException($"Embedded template '{name}' is missing from Awa2Wx.Core.");
        }
        using (stream)
        using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
        {
            return reader.ReadToEnd();
        }
    }
}
