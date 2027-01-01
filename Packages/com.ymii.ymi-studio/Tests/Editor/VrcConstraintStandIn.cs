using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    public class VRCRotationConstraint
    {
        public class Source { public Transform SourceTransform; public float Weight; }
        public bool IsActive;
        public float GlobalWeight = 1;
        public Transform TargetTransform;
        public List<Source> Sources = new List<Source>();
    }
}
