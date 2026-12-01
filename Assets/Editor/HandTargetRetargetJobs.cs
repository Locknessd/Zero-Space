namespace FrankRetarget.Editor
{
    public static partial class FrankRetargetBuilder
    {
        public static void CreateHandTargetTestAssets() => HandTargetRetargetSetup.CreateTestAssets();
        public static void ValidateHandTargetRetarget() => HandTargetRetargetValidation.Run();
    }
}
