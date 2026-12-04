using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace YARG.Themes
{
    internal sealed class GuitarThemeDefinition
    {
        internal readonly string Folder;
        internal readonly JObject Manifest;
        internal readonly Guid ParentId;

        public GuitarThemeDefinition(string folder, JObject manifest)
        {
            Folder = folder;
            Manifest = manifest;
            Guid.TryParse((string) manifest["extends"], out ParentId);
        }

        // Keep each property's owning folder when a child overrides only part of a component.
        public static Dictionary<string, (JToken Value, string Folder)> Resolve(
            IEnumerable<GuitarThemeDefinition> chain, string component)
        {
            var result = new Dictionary<string, (JToken, string)>(StringComparer.Ordinal);
            foreach (var definition in chain)
            {
                var token = definition.Manifest.SelectToken(component, false);
                if (token?.Type == JTokenType.Null)
                {
                    result.Clear();
                }
                else if (token is JObject properties)
                {
                    foreach (var property in properties.Properties())
                    {
                        if (property.Value.Type == JTokenType.Null)
                        {
                            result.Remove(property.Name);
                        }
                        else
                        {
                            result[property.Name] = (property.Value, definition.Folder);
                        }
                    }
                }
            }

            return result;
        }
    }
}
