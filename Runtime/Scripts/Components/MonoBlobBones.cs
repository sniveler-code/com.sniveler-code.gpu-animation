using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEngine;

namespace SnivelerCode.GpuAnimation.Runtime.Components
{
    [Serializable]
    public class MonoBlobBones
    {
        public List<string> BonesNames;

        public MonoBlobBones([NotNull] Transform[] bones)
        {
            int len = bones?.Length ?? 0;
            BonesNames = new List<string>(len);
            for (int i = 0; i < len; i++)
            {
                BonesNames.Add(bones[i].name);
            }
        }
    }
}
