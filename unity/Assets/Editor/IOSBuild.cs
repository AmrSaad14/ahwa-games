// After Unity writes the iPhone app's Xcode project (BuildScript.BuildIOS, run with -buildTarget iOS so this file is
// compiled): the Info.plist entries, the capabilities (push, Sign in with Apple), Apple's frameworks for
// Plugins/iOS, Swift for BBStore.swift, and the Podfile for LevelPlay (ads). unity-ios.yml runs `pod install` and
// builds the workspace on a Mac.
#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEngine;

public static class IOSBuild
{
    // ad networks' SKAdNetwork ids (Apple's install measurement without tracking): ironSource, Unity Ads, Google,
    // Meta, AppLovin, Mintegral, Vungle, Pangle and a few common partners (LevelPlay's full list can be added here)
    static readonly string[] SkAdNetworks = {
        "su67r6k2v3", "4dzt52r2t5", "cstr6suwn9", "v9wttpbfk9", "n38lu8286q", "ludvb6z3bs", "kbd757ywx3", "9t245vhmpl",
        "22mmun2rn5", "238da6jt44", "4fzdc2evr5", "2u9pt9hc89", "8s468mfl3y", "klf5c3l5u5", "ppxm28t8ap", "c6k4g5qg8m",
    };

    [PostProcessBuild(100)]
    public static void OnPostprocessBuild(BuildTarget target, string path)
    {
        if (target != BuildTarget.iOS) return;

        // Info.plist
        string plistPath = Path.Combine(path, "Info.plist");
        var plist = new PlistDocument(); plist.ReadFromFile(plistPath);
        var root = plist.root;
        root.SetString("NSUserTrackingUsageDescription", "This lets ads in Board Battles be more relevant to you. Free coins from ads stay the same either way. ده بيخلي الإعلانات مناسبة ليك أكتر، والكوينز المجانية زي ما هي في الحالتين.");
        root.SetBoolean("ITSAppUsesNonExemptEncryption", false);   // HTTPS only: no export compliance papers
        root.SetString("CFBundleDisplayName", "Board Battles");
        var sk = root.CreateArray("SKAdNetworkItems");
        foreach (var id in SkAdNetworks) sk.AddDict().SetString("SKAdNetworkIdentifier", id + ".skadnetwork");
        var bg = root.CreateArray("UIBackgroundModes"); bg.AddString("remote-notification");
        root.CreateArray("CFBundleLocalizations").AddString("ar");
        root["CFBundleLocalizations"].AsArray().AddString("en");
        root.SetString("CFBundleDevelopmentRegion", "ar");
        plist.WriteToFile(plistPath);

        // the project: Apple's frameworks for Plugins/iOS, Swift, and the capabilities
        string projPath = PBXProject.GetPBXProjectPath(path);
        var proj = new PBXProject(); proj.ReadFromFile(projPath);
        string app = proj.GetUnityMainTargetGuid(), fw = proj.GetUnityFrameworkTargetGuid();
        foreach (var f in new[] { "AuthenticationServices.framework", "StoreKit.framework", "PhotosUI.framework", "AppTrackingTransparency.framework", "UserNotifications.framework", "AVFoundation.framework", "AdSupport.framework" })
            proj.AddFrameworkToProject(fw, f, f == "AppTrackingTransparency.framework");
        foreach (var t in new[] { app, fw })
        {
            proj.SetBuildProperty(t, "SWIFT_VERSION", "5.0");
            proj.SetBuildProperty(t, "ENABLE_BITCODE", "NO");
            proj.SetBuildProperty(t, "IPHONEOS_DEPLOYMENT_TARGET", "15.0");
        }
        proj.SetBuildProperty(app, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "YES");
        proj.SetBuildProperty(fw, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "NO");
        proj.SetBuildProperty(fw, "CLANG_ENABLE_MODULES", "YES");
        proj.SetBuildProperty(fw, "DEFINES_MODULE", "YES");
        proj.WriteToFile(projPath);

        var caps = new ProjectCapabilityManager(projPath, "BoardBattles.entitlements", null, app);
        caps.AddPushNotifications(false);   // production push (App Store and TestFlight builds)
        caps.AddSignInWithApple();
        caps.WriteToFile();

        // CocoaPods: LevelPlay with the Unity Ads adapter, linked into UnityFramework (where BBAds.mm is)
        File.WriteAllText(Path.Combine(path, "Podfile"),
            "source 'https://cdn.cocoapods.org/'\n" +
            "platform :ios, '15.0'\n" +
            "use_frameworks! :linkage => :static\n\n" +
            "target 'UnityFramework' do\n" +
            "  pod 'IronSourceSDK', '~> 8.0'\n" +
            "  pod 'IronSourceUnityAdsAdapter', '~> 4.3'\n" +
            "end\n\n" +
            "target 'Unity-iPhone' do\n" +
            "end\n\n" +
            "post_install do |installer|\n" +
            "  installer.pods_project.targets.each do |t|\n" +
            "    t.build_configurations.each { |c| c.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '15.0' }\n" +
            "  end\n" +
            "end\n");
        Debug.Log("[build] iOS project ready: Info.plist, capabilities, Podfile");
    }
}
#endif
