using System;
using UnityEditor;
using UnityEngine;

namespace VRM2BS
{
    // Linux GUI editor only. Immediate -quit can tear down the job queue before analytics flushes.
    public static class LinuxCommands
    {
        public static void Vrm() => RunAndExit(VrmToAvatarConverter.Run);
        public static void Pmx() => RunAndExit(PmxAvatarConverter.Run);
        public static void Vrc() => RunAndExit(VrcAvatarConverter.Run);
        public static void ToVrm() => RunAndExit(AvatarToVrm.Run);
        public static void Preview() => RunAndExit(AvatarPreview.Run);

        private static void RunAndExit(Action run)
        {
            int exit = 1;
            try { run(); exit = 0; }
            catch (Exception ex) { Debug.LogException(ex); }
            finally { EditorApplication.delayCall += () => EditorApplication.Exit(exit); }
        }
    }
}
