using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace SkateStory_BepInEx.Runtime;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static new ManualLogSource Logger;
        
    private void Awake()
    {
        Logger = base.Logger;
        Logger.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");

        Logger.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is initialized!");
    }

    private void OnEnable()
    {
        Harmony.CreateAndPatchAll(typeof(Plugin));

        Logger.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is enabled!");
    }

    private void OnDisable()
    {
    }

    private void OnDestroy()
    {
    }

    [HarmonyPatch(typeof(SettingsMenu), "disableDebugSettings", MethodType.Getter)]
    [HarmonyPrefix]
    private static bool neverDisableDebugSettings()
    {
        Logger.LogInfo("Prevented debug settings from being disabled :)");
        return false;
    }

    [HarmonyPatch(typeof(FilmicCameraSettingMenu), "StartPhotoMode")]
    [HarmonyPostfix]
    private static void unlockPhotoCam()
    {
        FilmicCameraSettingMenu.instance.cameraMovement.characterController.motor.SetMovementCollisionsSolvingActivation(false);
        Logger.LogInfo("Unlocked Photo Mode Camera");
    }
}
