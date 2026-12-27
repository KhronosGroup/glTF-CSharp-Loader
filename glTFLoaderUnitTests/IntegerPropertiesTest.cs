using glTFLoader;
using glTFLoader.Schema;

using System.IO;
using System.Text;
using System.Text.Json;

using Xunit;

namespace glTFLoaderUnitTests
{
    public class IntegerPropertiesTest
    {
        [Fact]
        public void LoadModelReadsIntegerPropertiesInDecimalAndExponentNotation()
        {
            const string json = @"{
                ""asset"": {""version"": ""2.0""},
                ""buffers"": [{""byteLength"": 1.0}],
                ""bufferViews"": [{""buffer"": 0, ""byteLength"": 1e0}],
                ""scene"": 0.0,
                ""scenes"": [{""nodes"": [0]}],
                ""nodes"": [{""children"": [10e-1, 2.0e0]}, {}, {}]
            }";

            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var model = Interface.LoadModel(stream);
                Assert.Equal(1, model.Buffers[0].ByteLength);
                Assert.Equal(1, model.BufferViews[0].ByteLength);
                Assert.Equal(0, model.Scene);
                Assert.Equal(new[] { 1, 2 }, model.Nodes[0].Children);
            }
        }

        [Fact]
        public void IntegerAttributesAndNumericEnumsRoundTripAsNumbers()
        {
            const string json = @"{
                ""asset"": {""version"": ""2.0""},
                ""accessors"": [{""componentType"": 5126.0, ""count"": 3, ""type"": ""VEC3""}],
                ""meshes"": [{""primitives"": [{""attributes"": {""POSITION"": 0.0}, ""mode"": 0.5e1}]}]
            }";

            var model = Interface.DeserializeModel(json);
            Assert.Equal(Accessor.ComponentTypeEnum.FLOAT, model.Accessors[0].ComponentType);
            var primitive = model.Meshes[0].Primitives[0];
            Assert.Equal(0, primitive.Attributes["POSITION"]);
            Assert.Equal(MeshPrimitive.ModeEnum.TRIANGLE_STRIP, primitive.Mode);

            using (var saved = JsonDocument.Parse(model.SerializeModel()))
            {
                Assert.Equal(5126, saved.RootElement.GetProperty("accessors")[0].GetProperty("componentType").GetInt32());
            }
        }

        [Theory]
        [InlineData("0.00e999", 0)]
        [InlineData("0.1E+1", 1)]
        [InlineData("100.00e-2", 1)]
        [InlineData("21474836470e-1", int.MaxValue)]
        public void ReadsExactInt32Values(string value, int expected)
        {
            var json = @"{""asset"":{""version"":""2.0""},""scene"":" + value + "}";
            Assert.Equal(expected, Interface.DeserializeModel(json).Scene);
        }

        [Theory]
        [InlineData("1.5")]
        [InlineData("15e-1")]
        [InlineData("1e-400")]
        [InlineData("1.00000000000000000000000000000000000000000000000000000000000000001")]
        [InlineData("2147483648.0")]
        [InlineData("-2147483649e0")]
        [InlineData("1e9999999999")]
        [InlineData(@"""1""")]
        public void RejectsNonIntegersAndOverflow(string value)
        {
            var json = @"{""asset"":{""version"":""2.0""},""scene"":" + value + "}";
            var error = Assert.Throws<JsonException>(() => Interface.DeserializeModel(json));
            Assert.Equal("$.scene", error.Path);
        }
    }
}
