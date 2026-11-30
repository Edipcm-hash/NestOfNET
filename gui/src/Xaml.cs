using System;
using System.IO;
using System.Text;
using System.Windows.Markup;

namespace NestOfNET
{
    internal static class Xaml
    {
        public static T Load<T>(string resourceName) where T : class
        {
            var assembly = typeof(Xaml).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    var names = new StringBuilder();
                    foreach (string name in assembly.GetManifestResourceNames()) names.Append(name).Append(' ');
                    throw new InvalidOperationException("XAML kaynağı yok: " + resourceName + " (" + names + ")");
                }
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    object parsed = XamlReader.Parse(reader.ReadToEnd());
                    var typed = parsed as T;
                    if (typed == null) throw new InvalidCastException("XAML kökü " + typeof(T).Name + " değil: " + resourceName);
                    return typed;
                }
            }
        }
    }
}
