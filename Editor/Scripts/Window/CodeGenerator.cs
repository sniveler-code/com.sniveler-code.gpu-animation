#if UNITY_EDITOR

using System.Globalization;
using System.Text;
using SnivelerCode.GpuAnimation.Editor.Utils;

namespace SnivelerCode.GpuAnimation.Editor.Window
{
    public sealed class CodeGenerator : ICodeGenerator
    {
        public string GenerateParamsCode(PrefabInstance instance, string[] anims, string namespaceName)
        {
            var cb = new AnimatorCodeBuilder();
            cb.Line();
            cb.Line("using System.Collections.Generic;");
            cb.Line("using SnivelerCode.GpuAnimation.Runtime.Components;");
            cb.Line();

            using (cb.Block($"namespace {namespaceName}"))
            {
                using (cb.Block($"public static class Animator{instance.Name}"))
                {
                    for (int i = 0; i < anims.Length; i++)
                    {
                        cb.Line($"public const byte {anims[i]} = {i};");
                    }
                }

                using (cb.Block("public static partial class AnimatorParams"))
                {
                    using (cb.Block($"public static class {instance.Name}"))
                    {
                        for (byte i = 0; i < instance.Parameters.Count; i++)
                        {
                            string paramName = ToCamelCase(instance.Parameters[i].Name);
                            cb.Line($"public const byte {paramName} = {i};");
                        }

                        using (cb.Block("public enum Enum : byte"))
                        {
                            for (byte i = 0; i < instance.Parameters.Count; i++)
                            {
                                string paramName = ToCamelCase(instance.Parameters[i].Name);
                                cb.Line($"{paramName} = {i},");
                            }
                        }
                    }
                }
            }

            return cb.ToString();
        }

        public static string ToCamelCase(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            StringBuilder result = new StringBuilder(input.Length);
            bool nextUpper = true;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (char.IsLetterOrDigit(c))
                {
                    result.Append(nextUpper ? char.ToUpper(c, CultureInfo.InvariantCulture) : c);
                    nextUpper = false;
                }
                else
                {
                    nextUpper = true;
                }
            }

            return result.ToString();
        }
    }
}

#endif
