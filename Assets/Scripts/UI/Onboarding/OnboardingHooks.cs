namespace BlockPet.UI.Onboarding
{
    /// <summary>
    /// 新手導覽和既有系統之間的小開關（讓 CameraController 不用認識 OnboardingFlow）。
    /// </summary>
    public static class OnboardingHooks
    {
        static bool _hatchPhoto;

        /// <summary>新手導覽 ⑥：下一張相機照片是孵蛋那張（存一份到相機膠卷、不啟動拍照冷卻）。</summary>
        public static void ExpectHatchPhoto(bool on) => _hatchPhoto = on;

        /// <summary>相機餵食時呼叫：是孵蛋那張就回傳 true，並且只算這一次。</summary>
        public static bool TakeHatchPhoto()
        {
            bool on = _hatchPhoto;
            _hatchPhoto = false;
            return on;
        }
    }
}
