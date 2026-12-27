using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KhronosGroup.Gltf.Generator.JsonSchema
{
    public class SchemaLoader
    {
        private readonly List<string> m_directories;
        private readonly string m_rootSchemaName;

        public SchemaLoader(string rootSchemaFilePath)
        {
            rootSchemaFilePath = Path.GetFullPath(rootSchemaFilePath);
            m_directories = new List<string> { Path.GetDirectoryName(rootSchemaFilePath) };
            m_rootSchemaName = Path.GetFileName(rootSchemaFilePath);
        }
        public Dictionary<string, Schema> FileSchemas { get; private set; }

        /// Adds `dirPath` to the set of directories to look in for schema references
        public void AppendSchemaSearchDirectory(string dirPath)
        {
            m_directories.Add(dirPath);
        }

        public void ParseSchemas()
        {
            FileSchemas = new SchemaParser(m_directories).ParseSchemaTree(m_rootSchemaName);
        }
        public void ExpandSchemaReferences()
        {
            ExpandSchemaReferences(FileSchemas[m_rootSchemaName]);
        }

        private void ExpandSchemaReferences(Schema schema)
        {
            foreach (var typeReference in new TypeReferenceEnumerator(schema))
            {
                if (typeReference.IsReference)
                {
                    ExpandSchemaReferences(FileSchemas[typeReference.Name]);
                }
            }

            if (schema.Properties != null)
            {
                var keys = schema.Properties.Keys.ToArray();
                foreach (var key in keys)
                {
                    if (!string.IsNullOrEmpty(schema.Properties[key].ReferenceType))
                    {
                        schema.Properties[key] = FileSchemas[schema.Properties[key].ReferenceType];
                    }

                    ExpandSchemaReferences(schema.Properties[key]);
                }
            }

            if (schema.AdditionalProperties != null)
            {
                if (!string.IsNullOrEmpty(schema.AdditionalProperties.ReferenceType))
                {
                    schema.AdditionalProperties = FileSchemas[schema.AdditionalProperties.ReferenceType];
                }

                ExpandSchemaReferences(schema.AdditionalProperties);
            }

            if (schema.Items != null)
            {
                if (!string.IsNullOrEmpty(schema.Items.ReferenceType))
                {
                    schema.Items = FileSchemas[schema.Items.ReferenceType];
                }

                ExpandSchemaReferences(schema.Items);
            }
        }
        public void EvaluateInheritance()
        {
            EvaluateInheritance(FileSchemas[m_rootSchemaName]);
        }

        private void EvaluateInheritance(Schema schema)
        {
            foreach (var subSchema in new SchemaEnumerator(schema))
            {
                EvaluateInheritance(subSchema);
            }

            foreach (var typeReference in new TypeReferenceEnumerator(schema))
            {
                if (typeReference.IsReference)
                {
                    EvaluateInheritance(FileSchemas[typeReference.Name]);
                }
            }

            if (schema.AllOf == null) return;

            foreach (var typeRef in schema.AllOf)
            {
                var baseType = FileSchemas[typeRef.Name];

                if (schema.Properties != null && baseType.Properties != null)
                {
                    foreach (var property in baseType.Properties)
                    {
                        if (schema.Properties.TryGetValue(property.Key, out Schema value))
                        {
                            // A shared base may already have been expanded through another child.
                            if (ReferenceEquals(value, property.Value)) continue;

                            if (value.IsEmpty())
                            {
                                schema.Properties[property.Key] = property.Value;
                                schema.Properties[property.Key].WasAlreadyPopulatedFromBase = true;
                            }
                            else if (!value.WasAlreadyPopulatedFromBase)
                            {
                                throw new InvalidOperationException("Attempting to overwrite non-Default schema.");
                            }
                        }
                        else
                        {
                            schema.Properties.Add(property.Key, property.Value);
                        }
                    }
                }

                foreach (var property in baseType.GetType().GetProperties())
                {
                    if (!property.CanRead || !property.CanWrite) continue;

                    if (property.GetValue(schema) == null)
                    {
                        property.SetValue(schema, property.GetValue(baseType));
                    }
                }
            }

            // needed for inheritance generation..
            //schema.AllOf = null;
        }
        public void PostProcessSchema()
        {
            SetDefaults();
            SetExclusiveMinMax();
            EvaluateEnums();
            SetRequired();
        }

        private void SetDefaults()
        {
            foreach (var schema in FileSchemas.Values)
            {
                if (schema.Type == null)
                {
                    schema.Type = new[] { new TypeReference { IsReference = false, Name = "object" } };
                }
            }
        }

        private void SetExclusiveMinMax()
        {
            foreach (var schema in FileSchemas.Values)
            {
                if (schema.Properties != null)
                {
                    foreach (var property in schema.Properties)
                    {
                        var propertySchema = property.Value;

                        // Exclusive Min
                        if (propertySchema.RawExclusiveMinimum is bool)
                        {
                            // JSON schema draft-4, the old schema
                            propertySchema.ExclusiveMinimum = Convert.ToBoolean(
                                propertySchema.RawExclusiveMinimum);
                        }
                        else if (propertySchema.RawExclusiveMinimum is double ||
                                 propertySchema.RawExclusiveMinimum is long)
                        {
                            // JSON schema draft 2020-12, the new schema
                            propertySchema.Minimum = propertySchema.RawExclusiveMinimum;
                            propertySchema.ExclusiveMinimum = true;
                        }

                        // Exclusive Max
                        if (propertySchema.RawExclusiveMaximum is bool)
                        {
                            // JSON schema draft-4, the old schema
                            propertySchema.ExclusiveMaximum = Convert.ToBoolean(
                                propertySchema.RawExclusiveMaximum);
                        }
                        else if (propertySchema.RawExclusiveMaximum is double ||
                                 propertySchema.RawExclusiveMaximum is long)
                        {
                            // JSON schema draft 2020-12, the new schema
                            propertySchema.Maximum = propertySchema.RawExclusiveMaximum;
                            propertySchema.ExclusiveMaximum = true;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// In glTF 2.0 an enumeration is defined by a property that contains
        /// the "anyOf" object that contains an array containing multiple
        /// "const" objects and a single "type" object.
        ///
        ///   {
        ///     "properties" : {
        ///       "mimeType" : {
        ///         "anyOf" : [
        ///           { "const" : "image/jpeg" },
        ///           { "const" : "image/png" },
        ///           { "type" : "string" }
        ///         ]
        ///       }
        ///     }
        ///   }
        ///
        /// Newer schemas also declare the type on the property itself.
        /// </summary>
        private void EvaluateEnums()
        {
            foreach (var file in FileSchemas)
            {
                var schema = file.Value;
                // Extension enums can reuse the same numbers for unrelated values.
                bool useWebGlNames = file.Key == "accessor.schema.json" || file.Key == "accessor.sparse.indices.schema.json" ||
                    file.Key == "bufferView.schema.json" || file.Key == "mesh.primitive.schema.json" || file.Key == "sampler.schema.json";
                if (schema.Properties != null)
                {
                    foreach (var property in schema.Properties)
                    {
                        if (property.Value.Enum == null &&
                            property.Value.AnyOf?.Any(option => option.ContainsKey("const") || option.ContainsKey("enum")) == true)
                        {
                            property.Value.SetTypeFromAnyOf();
                            property.Value.SetValuesFromAnyOf(useWebGlNames);
                        }
                    }
                }
            }
        }

        private void SetRequired()
        {
            foreach (var schema in FileSchemas.Values)
            {
                if (schema.Required != null && schema.Required.Count > 0)
                {
                    foreach (var prop in schema.Required)
                    {
                        schema.Properties[prop] = schema.Properties[prop].AsRequired();
                    }
                }
            }
        }
    }
}
