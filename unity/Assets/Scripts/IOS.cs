// The iPhone's native calls (Plugins/iOS: BBNative.mm, BBStore.swift, BBAds.mm). Only on a real iPhone build:
// everywhere else these are never called (each caller checks UNITY_IOS && !UNITY_EDITOR).
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;

public static class IOS
{
    [DllImport("__Internal")] public static extern void BBiOS_OpenAuth(string url, string scheme);
    [DllImport("__Internal")] public static extern void BBiOS_AppleSignIn();
    [DllImport("__Internal")] public static extern void BBiOS_PushRegister();
    [DllImport("__Internal")] public static extern void BBiOS_PickPhoto();
    [DllImport("__Internal")] public static extern void BBiOS_Share(string text, string imagePath);
    [DllImport("__Internal")] public static extern void BBiOS_VoiceChat([MarshalAs(UnmanagedType.I1)] bool on);
    [DllImport("__Internal")] public static extern int BBiOS_MicState();
    [DllImport("__Internal")] public static extern void BBiOS_AskMic();
    [DllImport("__Internal")] public static extern void BBiOS_AskTracking();
    [DllImport("__Internal")] public static extern int BBiOS_TrackingState();

    [DllImport("__Internal")] public static extern void BBStore_Buy(string product, string accountToken);
    [DllImport("__Internal")] public static extern void BBStore_Restore();
    [DllImport("__Internal")] public static extern void BBStore_Finish(string transactionId);

    [DllImport("__Internal")] [return: MarshalAs(UnmanagedType.I1)] public static extern bool BBAds_Init(string key, string interId, string rewardId);
    [DllImport("__Internal")] public static extern void BBAds_ShowInterstitial();
    [DllImport("__Internal")] public static extern void BBAds_ShowRewarded();
    [DllImport("__Internal")] public static extern string BBAds_LastError();
}
#endif
