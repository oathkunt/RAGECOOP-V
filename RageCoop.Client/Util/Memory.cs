
using GTA;
using GTA.Math;
using RageCoop.Core;
using SHVDN;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RageCoop.Client
{
    internal unsafe class MemPatch
    {
        private readonly byte[] _data;
        private readonly byte[] _orginal;
        private readonly IntPtr _address;
        public MemPatch(byte* address, byte[] data)
        {
            _data = data;
            _orginal = new byte[data.Length];
            _address = (IntPtr)address;
            Marshal.Copy((IntPtr)address, _orginal, 0, data.Length);
        }
        public void Install()
        {
            Marshal.Copy(_data, 0, _address, _data.Length);
        }
        public void Uninstall()
        {
            Marshal.Copy(_orginal, 0, _address, _orginal.Length);
        }
    }

    internal static unsafe class Memory
    {
        public static MemPatch VignettingPatch;
        public static MemPatch VignettingCallPatch;
        public static MemPatch TimeScalePatch;
        /// <summary>
        /// True when running in GTA V Enhanced (GTA5_Enhanced.exe) under ScriptHookVDotNet Enhanced.
        /// </summary>
        public static readonly bool IsEnhanced = DetectEnhanced();
        private static bool _useShvdnWheelPatch;
        static Memory()
        {
            if (IsEnhanced)
            {
                // The Legacy byte pattern below does not exist in Enhanced. ScriptHookVDotNet Enhanced
                // ships the same weapon/radio wheel patch (no slow-mo, no vignette) for both editions.
                _useShvdnWheelPatch = true;
                return;
            }
            // Weapon/radio wheel slow-mo patch
            // Thanks @CamxxCore, https://github.com/CamxxCore/GTAVWeaponWheelMod
            var result = MemScanner.FindPatternNaive("\x38\x51\x64\x74\x19", "xxxxx");
            if (result == null)
            {
                // Fall back to the ScriptHookVDotNet patch instead of failing to connect.
                _useShvdnWheelPatch = true;
                return;
            }
            var address = result + 26;
            address = address + *(int*)address + 4u;
            VignettingPatch = new MemPatch(address, new byte[] { RET, 0x90, 0x90, 0x90, 0x90 });
            VignettingCallPatch = new MemPatch(result + 8, new byte[] { 0x90, 0x90, 0x90, 0x90, 0x90 });
            TimeScalePatch = new MemPatch(result + 34, new byte[] { XOR_32_64, 0xD2 });

        }
        private static bool DetectEnhanced()
        {
            try
            {
                return string.Equals(System.Diagnostics.Process.GetCurrentProcess().MainModule.ModuleName,
                    "GTA5_Enhanced.exe", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return (int)Game.Version >= 1001; // Enhanced builds start at 1001 in ScriptHookVDotNet's GameVersion enum
            }
        }
        public static void ApplyPatches()
        {
            if (_useShvdnWheelPatch)
            {
                SetShvdnSelectionWheels(true);
                return;
            }
            VignettingPatch?.Install();
            VignettingCallPatch?.Install();
            TimeScalePatch?.Install();
        }
        public static void RestorePatches()
        {
            if (_useShvdnWheelPatch)
            {
                SetShvdnSelectionWheels(false);
                return;
            }
            VignettingPatch?.Uninstall();
            VignettingCallPatch?.Uninstall();
            TimeScalePatch?.Uninstall();
        }
        // Game.UseMpSelectionWheels only exists in ScriptHookVDotNet Enhanced; keeping the call in its own
        // non-inlined method means the JIT never resolves it on Legacy ScriptHookVDotNet builds that lack it.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void SetShvdnSelectionWheels(bool enable)
        {
            try
            {
                UseMpSelectionWheels(enable);
            }
            catch (MissingMethodException)
            {
                // Legacy ScriptHookVDotNet without the API and no Legacy pattern match: skip the cosmetic patch.
                _useShvdnWheelPatch = false;
                VignettingPatch = VignettingCallPatch = TimeScalePatch = null;
            }
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void UseMpSelectionWheels(bool enable) => Game.UseMpSelectionWheels(enable);
        #region PATCHES
        #endregion
        #region OFFSET-CONST
        public const int PositionOffset = 144;
        public const int VelocityOffset = 800;
        public const int MatrixOffset = 96;
        #endregion
        #region OPCODE
        private const byte XOR_32_64 = 0x31;
        private const byte RET = 0xC3;
        #endregion
        public static Vector3 ReadPosition(this Entity e) => ReadVector3(e.MemoryAddress + PositionOffset);
        public static Quaternion ReadQuaternion(this Entity e) => Quaternion.RotationMatrix(e.Matrix);
        public static Vector3 ReadRotation(this Entity e) => e.ReadQuaternion().ToEulerDegrees();
        // The ped velocity field offset is only verified on Legacy; Enhanced reads it through the native.
        public static Vector3 ReadVelocity(this Ped e) => IsEnhanced ? e.Velocity : ReadVector3(e.MemoryAddress + VelocityOffset);
        public static Vector3 ReadVector3(IntPtr address)
        {
            float* ptr = (float*)address.ToPointer();
            return new Vector3()
            {
                X = *ptr,
                Y = ptr[1],
                Z = ptr[2]
            };
        }
        public static List<int> FindOffset(float toSearch, IntPtr start, int range = 1000, float tolerance = 0.01f)
        {
            var foundOffsets = new List<int>(100);
            for (int i = 0; i <= range; i++)
            {
                var val = MemDataMarshal.ReadFloat(start + i);
                if (Math.Abs(val - toSearch) < tolerance)
                {
                    foundOffsets.Add(i);
                }
            }
            return foundOffsets;
        }
    }
}
