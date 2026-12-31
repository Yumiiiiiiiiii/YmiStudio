namespace Ymi.PhotoStudio
{
    public static class FacePresets
    {
        public static readonly string[] Names =
        { "顔を明るく", "前髪の影を軽減", "目元を明るく", "透明感のある肌", "柔らかい影", "アニメ調の影", "自然な陰影", "映画風の陰影", "逆光ポートレート", "夜景向け補助光", "影なし商品撮影" };

        public static void Apply(ShotState s, int index)
        {
            var f = new FaceState();
            var sh = s.shadow;
            sh.strength = 1; sh.soft = true; sh.avatarNoReceive = false;
            switch (index)
            {
                case 0: f.brightness = 0.18f; f.shadowReduce = 0.3f; break;
                case 1: f.bangs = 1; f.eyes = 0.12f; break;
                case 2: f.eyes = 0.3f; break;
                case 3: f.brightness = 0.12f; f.temperature = -0.25f; f.shadowReduce = 0.5f; f.cheeks = 0.06f; break;
                case 4: f.shadowReduce = 0.6f; sh.strength = 0.5f; break;
                case 5: sh.soft = false; sh.strength = 1; f.brightness = 0.05f; break;
                case 6: f.fill = 0.2f; f.chin = -0.1f; break;
                case 7: f.fill = 0.35f; f.fillYaw = -70; f.chin = -0.25f; f.nose = 0.08f; f.brightness = -0.08f; break;
                case 8: f.brightness = 0.3f; f.eyes = 0.12f; f.temperature = 0.2f; f.shadowReduce = 0.4f; break;
                case 9: f.fill = 0.45f; f.fillYaw = 30; f.temperature = -0.15f; f.brightness = 0.12f; break;
                case 10: sh.strength = 0; sh.avatarNoReceive = true; f.shadowReduce = 1; f.brightness = 0.05f; break;
            }
            s.face = f;
        }
    }
}
