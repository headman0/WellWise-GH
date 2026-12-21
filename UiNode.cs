namespace WellWise
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteObjects.UiElement;
    using GameOffsets.Objects.UiElement;

    /// <summary>
    ///     Lightweight read-only view of one game UI element. Nodes are cached per scan so
    ///     tree walks do not re-read the same element over and over. Values are snapshotted
    ///     lazily on first access; start a new scan (<see cref="BeginScan"/>) to refresh them.
    /// </summary>
    public sealed class UiNode
    {
        private const int MaxParentChainDepth = 64;
        private const int MaxChildren = 500;

        private readonly UiTree tree;
        private bool offsetLoaded;
        private bool offsetValid;
        private UiElementBaseOffset offset;
        private List<UiNode>? children;
        private bool textLoaded;
        private string text = string.Empty;
        private bool parentLoaded;
        private UiNode? parent;
        private bool rectLoaded;
        private RectangleF rect;
        private bool? visibleLocal;
        private bool? visible;

        internal UiNode(UiTree tree, long address)
        {
            this.tree = tree;
            this.Address = address;
        }

        /// <summary>
        ///     Gets the raw address of the UI element.
        /// </summary>
        public long Address { get; }

        /// <summary>
        ///     Gets the label text of this UI element (empty for non-label elements).
        /// </summary>
        public string Text
        {
            get
            {
                if (!this.textLoaded)
                {
                    this.textLoaded = true;
                    try
                    {
                        this.text = UiElementBase.ReadLabelText(this.Ptr) ?? string.Empty;
                    }
                    catch
                    {
                        this.text = string.Empty;
                    }
                }

                return this.text;
            }
        }

        /// <summary>
        ///     Gets the label text without markup. GameHelper exposes a single label string,
        ///     so this is the same as <see cref="Text"/>.
        /// </summary>
        public string TextNoTags => this.Text;

        /// <summary>
        ///     Gets a value indicating whether the element's own visibility flag is set.
        /// </summary>
        public bool IsVisibleLocal
        {
            get
            {
                if (this.visibleLocal == null)
                {
                    this.visibleLocal = this.TryGetOffset(out var data) &&
                                        UiElementBaseFuncs.IsVisibleChecker(data.Flags);
                }

                return this.visibleLocal.Value;
            }
        }

        /// <summary>
        ///     Gets a value indicating whether the element and all of its ancestors are visible.
        /// </summary>
        public bool IsVisible
        {
            get
            {
                if (this.visible.HasValue)
                {
                    return this.visible.Value;
                }

                bool result = true;
                var current = this;
                int depth = 0;
                while (current != null)
                {
                    if (depth++ >= MaxParentChainDepth || !current.IsVisibleLocal)
                    {
                        result = false;
                        break;
                    }

                    current = current.Parent;
                }

                this.visible = result;
                return result;
            }
        }

        /// <summary>
        ///     Gets the absolute screen-space rectangle of the element, or an empty rectangle
        ///     when the element (or an ancestor) is hidden or the size is not positive.
        /// </summary>
        public RectangleF GetClientRectCache
        {
            get
            {
                if (!this.rectLoaded)
                {
                    this.rectLoaded = true;
                    this.rect = RectangleF.Empty;
                    try
                    {
                        if (PluginUiElementReflection.TryGetAbsoluteRect(this.Ptr, out var position, out var size))
                        {
                            this.rect = new RectangleF(position.X, position.Y, size.X, size.Y);
                        }
                    }
                    catch
                    {
                        this.rect = RectangleF.Empty;
                    }
                }

                return this.rect;
            }
        }

        /// <summary>
        ///     Gets the child UI elements.
        /// </summary>
        public List<UiNode> Children
        {
            get
            {
                if (this.children != null)
                {
                    return this.children;
                }

                var result = new List<UiNode>();
                this.children = result;
                if (!this.TryGetOffset(out var data))
                {
                    return result;
                }

                long first = data.ChildrensPtr.First.ToInt64();
                long last = data.ChildrensPtr.Last.ToInt64();
                if (first == 0 || last <= first)
                {
                    return result;
                }

                long count = (last - first) / IntPtr.Size;
                if (count <= 0 || count > MaxChildren)
                {
                    return result;
                }

                for (long i = 0; i < count; i++)
                {
                    if (!Core.Process.TryRead<IntPtr>(new IntPtr(first + (i * IntPtr.Size)), out var childPtr) ||
                        childPtr == IntPtr.Zero)
                    {
                        continue;
                    }

                    result.Add(this.tree.Get(childPtr));
                }

                return result;
            }
        }

        /// <summary>
        ///     Gets the parent UI element, if any.
        /// </summary>
        public UiNode? Parent
        {
            get
            {
                if (!this.parentLoaded)
                {
                    this.parentLoaded = true;
                    if (this.TryGetOffset(out var data) && data.ParentPtr != IntPtr.Zero)
                    {
                        this.parent = this.tree.Get(data.ParentPtr);
                    }
                }

                return this.parent;
            }
        }

        private IntPtr Ptr => new(this.Address);

        /// <summary>
        ///     Gets a node for the given address from the current scan tree. Returns null for a
        ///     zero address.
        /// </summary>
        public static UiNode? FromAddress(IntPtr address)
            => address == IntPtr.Zero ? null : UiTree.Current.Get(address);

        /// <summary>
        ///     Gets a node for the given address from the current scan tree. Returns null for a
        ///     zero address.
        /// </summary>
        public static UiNode? FromAddress(long address)
            => address == 0 ? null : UiTree.Current.Get(address);

        /// <summary>
        ///     Starts a new scan; all nodes created afterwards read fresh data from the game.
        /// </summary>
        public static void BeginScan() => UiTree.BeginScan();

        /// <summary>
        ///     Gets the label text (mirrors the ExileCore2 Element.GetText shape).
        /// </summary>
        public string GetText() => this.Text;

        private bool TryGetOffset(out UiElementBaseOffset data)
        {
            if (!this.offsetLoaded)
            {
                this.offsetLoaded = true;
                this.offsetValid = Core.Process.TryRead<UiElementBaseOffset>(this.Ptr, out this.offset) &&
                                    (this.offset.Self == this.Ptr || this.offset.Self == IntPtr.Zero);
            }

            data = this.offset;
            return this.offsetValid;
        }
    }

    /// <summary>
    ///     Per-scan node cache. One tree is created for every top-level Well read.
    /// </summary>
    internal sealed class UiTree
    {
        [ThreadStatic]
        private static UiTree? current;

        private readonly Dictionary<long, UiNode> nodes = new();

        public static UiTree Current => current ??= new UiTree();

        public static void BeginScan() => current = new UiTree();

        public UiNode Get(IntPtr address) => this.Get(address.ToInt64());

        public UiNode Get(long address)
        {
            if (!this.nodes.TryGetValue(address, out var node))
            {
                node = new UiNode(this, address);
                this.nodes[address] = node;
            }

            return node;
        }
    }
}
