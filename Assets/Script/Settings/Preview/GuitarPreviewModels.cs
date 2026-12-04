using System.Collections.Generic;
using UnityEngine;
using YARG.Gameplay.Visuals;

namespace YARG.Settings.Preview
{
    internal sealed class GuitarPreviewModels : MonoBehaviour
    {
        public List<FakeNote.NoteTypePair> StarPowerGroups;
        public SustainLine NormalSustain;
        public SustainLine OpenSustain;
    }
}
