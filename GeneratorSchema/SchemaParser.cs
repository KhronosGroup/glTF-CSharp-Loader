using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace KhronosGroup.Gltf.Generator.JsonSchema
{
    public class SchemaParser
    {
        private List<string> m_directories;

        public SchemaParser(List<string> searchDirectories)
        {
            m_directories = searchDirectories;
        }

        private Dictionary<string, Schema> FileSchemas { get; set; }

        public Dictionary<string, Schema> ParseSchemaTree(string rootFile)
        {
            FileSchemas = new Dictionary<string, Schema>();
            ParseSchema(rootFile);
            return FileSchemas;
        }

        private void ParseSchema(string schemaFile)
        {
            if (FileSchemas.ContainsKey(schemaFile))
            {
                return;
            }

            var schema = Deserialize(schemaFile);

            // Preserve the public class names of the two renamed core schemas.
            if (schemaFile == "material.textureInfo.schema.json") schema.Title = "Texture Info";
            if (schemaFile == "extensions.schema.json") schema.Title = "Extension";

            // Core glTF schemas now use a top-level $ref for the base type
            // previously expressed as allOf. Keep property and item refs intact.
            if (!string.IsNullOrWhiteSpace(schema.ReferenceType))
            {
                var bases = new List<TypeReference>
                {
                    new TypeReference { IsReference = true, Name = schema.ReferenceType }
                };
                if (schema.AllOf != null) bases.AddRange(schema.AllOf);
                schema.AllOf = bases;
                schema.ReferenceType = null;
            }

            FileSchemas.Add(schemaFile, schema);
            ParseSchemasReferencedFromSchema(schema);
        }

        private void ParseSchemasReferencedFromSchema(Schema schema)
        {
            if (schema.Type != null)
            {
                foreach (var type in schema.Type)
                {
                    if (!type.IsReference) continue;

                    ParseSchema(type.Name);
                }
            }

            if (schema.Properties != null)
            {
                foreach (var property in schema.Properties)
                {
                    if (string.IsNullOrWhiteSpace(property.Value.ReferenceType))
                    {
                        ParseSchemasReferencedFromSchema(property.Value);
                        continue;
                    }

                    ParseSchema(property.Value.ReferenceType);
                }
            }

            if (schema.AllOf != null)
            {
                foreach (var typeRef in schema.AllOf)
                {
                    if (typeRef.IsReference)
                    {
                        ParseSchema(typeRef.Name);
                    }
                }
            }

            if (schema.AdditionalProperties != null)
            {
                if (!string.IsNullOrWhiteSpace(schema.AdditionalProperties.ReferenceType))
                {
                    ParseSchema(schema.AdditionalProperties.ReferenceType);
                }

                if (schema.AdditionalProperties.Type != null)
                {
                    foreach (var type in schema.AdditionalProperties.Type)
                    {
                        if (!type.IsReference) continue;

                        ParseSchema(type.Name);
                    }
                }
            }

            if (schema.Items != null)
            {
                if (!string.IsNullOrWhiteSpace(schema.Items.ReferenceType))
                {
                    ParseSchema(schema.Items.ReferenceType);
                }

                if (schema.Items.AdditionalProperties != null)
                {
                    ParseSchemasReferencedFromSchema(schema.Items);
                }
            }
        }

        private Schema Deserialize(string fileName)
        {
            for (var i = 0; i < m_directories.Count; i++)
            {
                try
                {
                    return JsonConvert.DeserializeObject<Schema>(
                    File.ReadAllText(Path.Combine(m_directories[i], fileName))
                        .Replace("\"$ref\"", "__ref__"));
                }
                catch (System.IO.FileNotFoundException)
                {
                    if (i == m_directories.Count -1)
                    {
                        throw;
                    }
                }
            }

            // Should not be hit; either we'll Deserialize a file or raise an exception
            return null;
        }
    }
}
