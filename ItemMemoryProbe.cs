namespace WellWise
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;
    using System.Text;
    using GameHelper;
    using GameHelper.Plugin;
    using GameOffsets.Natives;
    using GameOffsets.Objects.Components;
    using GameOffsets.Objects.States.InGameState;

    /// <summary>
    ///     Read-only probes for item entities behind UI slots and the item components they own.
    ///     GameHelper exposes no typed Well-window API, so the plugin follows the same raw
    ///     memory shapes GameHelper itself uses (ItemStruct -> EntityDetails -> component map).
    /// </summary>
    internal static class ItemMemoryProbe
    {
        /// <summary>Item level field on the item Mods component (validated against tooltip levels).</summary>
        public const int ModsItemLevelOffset = 0x240;

        /// <summary>Rarity field on the item Mods component (GameHelper ModsOffsets.Details0.Rarity).</summary>
        public const int ModsRarityOffset = 0x94;

        /// <summary>Item entity pointer carried by inventory/ritual item-slot UI elements.</summary>
        public const int UiElementItemOffset = 0x4E0;

        /// <summary>Previous item-slot layout offset kept as a fallback probe.</summary>
        public const int UiElementItemOffsetAlt = 0x4F8;

        private const int MaxComponents = 64;

        public sealed record EntityProbeResult(
            IntPtr Address,
            string Path,
            string BaseItemName,
            string InternalName,
            int ItemLevel,
            int Rarity,
            bool HasBaseComponent,
            bool HasModsComponent,
            string ComponentNames,
            string ModsHex);

        public static bool TryReadPtr(IntPtr address, out IntPtr value)
        {
            value = IntPtr.Zero;
            if (address == IntPtr.Zero)
                return false;

            if (!Core.Process.TryRead(address, out IntPtr raw))
                return false;

            value = raw;
            return true;
        }

        public static string ReadStdWString(StdWString value)
        {
            try
            {
                const int MaxAllowed = 1000;
                if (value.Length <= 0 || value.Length > MaxAllowed || value.Capacity <= 0 || value.Capacity > MaxAllowed)
                    return string.Empty;

                if (value.Capacity <= 8)
                {
                    var bytes = new byte[16];
                    BitConverter.GetBytes(value.Buffer.ToInt64()).CopyTo(bytes, 0);
                    BitConverter.GetBytes(value.ReservedBytes.ToInt64()).CopyTo(bytes, 8);
                    string inline = Encoding.Unicode.GetString(bytes);
                    int nullIndex = inline.IndexOf('\0');
                    if (nullIndex >= 0)
                        inline = inline[..nullIndex];
                    return inline.Length > value.Length ? inline[..value.Length] : inline;
                }

                return ReadUnicode(value.Buffer, value.Length);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string ReadUnicodeZ(IntPtr address, int maxChars = 128)
        {
            if (address == IntPtr.Zero)
                return string.Empty;

            var builder = new StringBuilder();
            for (int i = 0; i < maxChars; i++)
            {
                if (!Core.Process.TryRead(new IntPtr(address.ToInt64() + (i * 2)), out ushort ch))
                    break;
                if (ch == 0)
                    break;
                builder.Append((char)ch);
            }

            return builder.ToString();
        }

        public static string ReadAsciiZ(IntPtr address, int maxChars = 128)
        {
            if (address == IntPtr.Zero)
                return string.Empty;

            var builder = new StringBuilder();
            for (int i = 0; i < maxChars; i++)
            {
                if (!Core.Process.TryRead(new IntPtr(address.ToInt64() + i), out byte ch))
                    break;
                if (ch == 0)
                    break;
                builder.Append((char)ch);
            }

            return builder.ToString();
        }

        public static bool TryGetEntityComponents(IntPtr entityAddress, out string path, out Dictionary<string, IntPtr> components)
        {
            path = string.Empty;
            components = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            if (entityAddress == IntPtr.Zero)
                return false;

            if (!Core.Process.TryRead(entityAddress, out ItemStruct item))
                return false;

            if (item.EntityDetailsPtr == IntPtr.Zero ||
                !Core.Process.TryRead(item.EntityDetailsPtr, out EntityDetails details))
            {
                return false;
            }

            path = ReadStdWString(details.name);
            if (string.IsNullOrWhiteSpace(path))
                return false;

            if (details.ComponentLookUpPtr == IntPtr.Zero ||
                !Core.Process.TryRead(details.ComponentLookUpPtr, out ComponentLookUpStruct lookup))
            {
                return false;
            }

            var componentPointers = ReadPointerVector(item.ComponentListPtr);
            var nameAndIndexes = ReadComponentLookup(lookup.ComponentsNameAndIndex);
            foreach (var (name, index) in nameAndIndexes)
            {
                if (index < 0 || index >= componentPointers.Count)
                    continue;

                IntPtr componentAddress = componentPointers[index];
                if (componentAddress != IntPtr.Zero)
                    components[name] = componentAddress;
            }

            return components.Count > 0;
        }

        public static bool TryProbeItemEntity(IntPtr entityAddress, bool includeHex, out EntityProbeResult? result)
        {
            result = null;
            if (!TryGetEntityComponents(entityAddress, out string path, out var components))
                return false;

            string baseItemName = string.Empty;
            string internalName = string.Empty;
            bool hasBase = false;
            if (TryGetComponent(components, "Base", out var baseAddress))
            {
                hasBase = true;
                try
                {
                    if (Core.Process.TryRead(baseAddress, out BaseOffsets baseOffsets))
                    {
                        if (baseOffsets.DisplayNameRowPtr != IntPtr.Zero &&
                            TryReadPtr(new IntPtr(baseOffsets.DisplayNameRowPtr.ToInt64() + BaseOffsets.DisplayNameOffset), out var namePtr))
                        {
                            baseItemName = ReadUnicodeZ(namePtr);
                        }

                        if (baseOffsets.BaseItemTypesRowPtr != IntPtr.Zero &&
                            TryReadPtr(baseOffsets.BaseItemTypesRowPtr, out var idPtr))
                        {
                            internalName = ReadUnicodeZ(idPtr);
                        }
                    }
                }
                catch
                {
                    // A torn item read just yields an incomplete snapshot.
                }
            }

            int itemLevel = 0;
            int rarity = 0;
            bool hasMods = false;
            string modsHex = string.Empty;
            if (TryGetComponent(components, "Mods", out var modsAddress))
            {
                hasMods = true;
                if (Core.Process.TryRead(new IntPtr(modsAddress.ToInt64() + ModsItemLevelOffset), out int level) &&
                    level is > 0 and <= 100)
                {
                    itemLevel = level;
                }

                if (Core.Process.TryRead(new IntPtr(modsAddress.ToInt64() + ModsRarityOffset), out int rarityValue) &&
                    rarityValue is >= 0 and <= 10)
                {
                    rarity = rarityValue;
                }

                if (includeHex)
                    modsHex = ReadHex(modsAddress, 0, 0x280);
            }

            result = new EntityProbeResult(
                entityAddress,
                path,
                baseItemName,
                internalName,
                itemLevel,
                rarity,
                hasBase,
                hasMods,
                string.Join(",", components.Keys),
                modsHex);
            return true;
        }

        public static string ReadHex(IntPtr address, int startOffset, int length)
        {
            if (address == IntPtr.Zero || length <= 0)
                return string.Empty;

            var builder = new StringBuilder(length * 3);
            for (int i = 0; i < length; i++)
            {
                if ((i % 16) == 0)
                    builder.Append($"\n    +0x{startOffset + i:X3}: ");

                if (Core.Process.TryRead(new IntPtr(address.ToInt64() + startOffset + i), out byte value))
                    builder.Append(value.ToString("X2")).Append(' ');
                else
                    builder.Append("?? ");
            }

            return builder.ToString();
        }

        /// <summary>
        ///     Validates that a candidate pointer is an item entity and returns its metadata path.
        /// </summary>
        public static bool TryValidateItemAddress(IntPtr address, out string path, out string failureReason)
            => PluginUiElementReflection.TryValidateItemAddress(address, out path, out failureReason);

        private static bool TryGetComponent(Dictionary<string, IntPtr> components, string name, out IntPtr address)
        {
            if (components.TryGetValue(name, out address) && address != IntPtr.Zero)
                return true;

            foreach (var pair in components)
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase) && pair.Value != IntPtr.Zero)
                {
                    address = pair.Value;
                    return true;
                }
            }

            address = IntPtr.Zero;
            return false;
        }

        private static List<IntPtr> ReadPointerVector(StdVector vector)
        {
            var result = new List<IntPtr>();
            try
            {
                long first = vector.First.ToInt64();
                long last = vector.Last.ToInt64();
                if (first <= 0 || last <= first)
                    return result;

                long count = (last - first) / IntPtr.Size;
                if (count <= 0 || count > MaxComponents)
                    return result;

                for (long i = 0; i < count; i++)
                {
                    if (TryReadPtr(new IntPtr(first + (i * IntPtr.Size)), out var pointer))
                        result.Add(pointer);
                    else
                        result.Add(IntPtr.Zero);
                }
            }
            catch
            {
                result.Clear();
            }

            return result;
        }

        private static List<(string Name, int Index)> ReadComponentLookup(StdVector vector)
        {
            var result = new List<(string Name, int Index)>();
            try
            {
                long first = vector.First.ToInt64();
                long last = vector.Last.ToInt64();
                if (first <= 0 || last <= first)
                    return result;

                int stride = Marshal.SizeOf<ComponentNameAndIndexStruct>();
                if (stride <= 0)
                    return result;

                long count = (last - first) / stride;
                if (count <= 0 || count > MaxComponents)
                    return result;

                for (long i = 0; i < count; i++)
                {
                    if (!Core.Process.TryRead(new IntPtr(first + (i * stride)), out ComponentNameAndIndexStruct entry))
                        continue;

                    string name = ReadAsciiZ(entry.NamePtr, 64);
                    if (!string.IsNullOrWhiteSpace(name))
                        result.Add((name, entry.Index));
                }
            }
            catch
            {
                result.Clear();
            }

            return result;
        }

        private static string ReadUnicode(IntPtr address, int codeUnits)
        {
            if (address == IntPtr.Zero || codeUnits <= 0)
                return string.Empty;

            var builder = new StringBuilder(codeUnits);
            for (int i = 0; i < codeUnits; i++)
            {
                if (!Core.Process.TryRead(new IntPtr(address.ToInt64() + (i * 2)), out ushort ch))
                    break;
                if (ch == 0)
                    break;
                builder.Append((char)ch);
            }

            return builder.ToString();
        }
    }
}
