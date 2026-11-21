using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static partial class FrankRetargetBuilder
    {
        internal const string PhantomScene = "Assets/Scenes/BOMPepe_PhantomCamera.unity";
        internal const string PhantomReview = "GeneratedAssets/PepeShowcase/PhantomCameraPreview";

        [MenuItem("Tools/Pepe Showcase/Create Pepe Phantom camera preview")]
        public static void CreatePepePhantomCamera()
        {
            Directory.CreateDirectory(PhantomReview);
            if (SceneManager.GetSceneByPath(PhantomScene).isLoaded)
                throw new InvalidOperationException("Close the preview scene before updating its camera.");
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(PhantomScene) &&
                !AssetDatabase.CopyAsset(PepeShowcaseSetup.BomScenePath, PhantomScene))
                throw new IOException("Could not create the Pepe camera preview scene.");
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.OpenScene(PhantomScene, OpenSceneMode.Additive);
            try
            {
                var showcase = scene.GetRootGameObjects().Select(root => root.GetComponent<PepeAttackShowcase>())
                    .Single(item => item);
                var director = showcase.director;
                director.cinematicAttackReference = true;
                director.phantomBladeReference = true;
                director.phantomLockedDistance = 9.3f;
                director.phantomLockedYaw = 35;
                director.referenceDistance = 4.4f;
                director.referenceFollowSmoothing = .18f;
                director.fieldOfView = 44;
                director.margin = .025f;
                showcase.autoPlay = true;
                showcase.loop = false;
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save preview camera.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }

        [MenuItem("Tools/Pepe Showcase/Record Pepe Phantom camera preview")]
        public static void RecordPepePhantomCamera() => PepeCameraPreview.Begin();

        public static void ValidatePepePhantomCamera() => PepeShowcaseCapture.ValidatePhantomCamera();
    }
}
