namespace TrueBinaryStarPlugin
{
    internal static class ShaderPatch
    {
        const string Entry = "void __pixel_shader";
        const string Sun = "shaded += MainDirectionalLight(input) * shadow * lightAO;";

        // Returns null if the game's shader doesn't look as expected.
        public static string Apply(string source)
        {
            if (source.Contains("Star2.hlsli")) return source;
            if (!source.Contains(Entry) || !source.Contains(Sun)) return null;
            return source
                .Replace(Entry, "#include \"Star2.hlsli\"\n\n" + Entry)
                .Replace(Sun, Sun + "\nshaded += EvalStar2Light(input, SampleStar2Shadow(input.position));");
        }
    }
}