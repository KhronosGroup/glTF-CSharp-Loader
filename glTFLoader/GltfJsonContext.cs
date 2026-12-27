using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using glTFLoader.Schema;

namespace glTFLoader
{
    public partial class GltfJsonContext : IJsonTypeInfoResolver
    {
        public static partial void TypeInfoModifier(JsonTypeInfo info); // (defined in generated part)
        public static readonly IJsonTypeInfoResolver TypeInfoResolver = BaseGltfJsonContext.Default.WithAddedModifier(TypeInfoModifier);
        
        public static readonly GltfJsonContext Default = CreateContext(false);
        public static readonly GltfJsonContext Indented = CreateContext(true);

        private static GltfJsonContext CreateContext(bool indented)
        {
            var options = new JsonSerializerOptions { WriteIndented = indented };

            // Numeric enums use separate converters in System.Text.Json. Register
            // each concrete type so the source-generated context needs no reflection.
            void AddInteger<T>(Func<int, T> read, Func<T, int> write) =>
                options.Converters.Add(new IntegerConverter<T>(read, write));

            AddInteger(n => n, n => n);
            AddInteger(n => (Accessor.ComponentTypeEnum)n, e => (int)e);
            AddInteger(n => (AccessorSparseIndices.ComponentTypeEnum)n, e => (int)e);
            AddInteger(n => (BufferView.TargetEnum)n, e => (int)e);
            AddInteger(n => (MeshPrimitive.ModeEnum)n, e => (int)e);
            AddInteger(n => (Sampler.MagFilterEnum)n, e => (int)e);
            AddInteger(n => (Sampler.MinFilterEnum)n, e => (int)e);
            AddInteger(n => (Sampler.WrapSEnum)n, e => (int)e);
            AddInteger(n => (Sampler.WrapTEnum)n, e => (int)e);
            return new GltfJsonContext(options);
        }

        private readonly JsonSerializerOptions _options;
        private JsonTypeInfo<Gltf> _gltf;
        public JsonTypeInfo<Gltf> Gltf => _gltf ??= (JsonTypeInfo<Gltf>)_options.GetTypeInfo(typeof(Gltf));

        public GltfJsonContext(JsonSerializerOptions options)
        {
            _options = options;
            _options.TypeInfoResolver ??= TypeInfoResolver;
            _options.MakeReadOnly();
        }

        public JsonTypeInfo GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            return options.GetTypeInfo(type);
        }
    }
}