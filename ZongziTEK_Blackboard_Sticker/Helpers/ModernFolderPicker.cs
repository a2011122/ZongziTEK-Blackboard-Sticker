using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class ModernFolderPicker
    {
        private const uint FOS_PICKFOLDERS = 0x00000020;
        private const uint FOS_PATHMUSTEXIST = 0x00000800;
        private const uint SIGDN_FILESYSPATH = 0x80058000;
        private const uint SIGDN_URL = 0x80068000;
        private const uint SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;

        [ComImport]
        [Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRCW
        {
        }

        [ComImport]
        [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig]
            int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
            void AddPlace(IShellItem psi, int fdap);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr pFilter);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, out IntPtr ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

        public static string Show(Window owner, string initialPath)
        {
            IFileDialog dialog = null;
            try
            {
                dialog = (IFileDialog)new FileOpenDialogRCW();
                dialog.GetOptions(out uint options);
                dialog.SetOptions(options | FOS_PICKFOLDERS | FOS_PATHMUSTEXIST);
                dialog.SetTitle("选择要用作教学工具的文件夹");
                dialog.SetOkButtonLabel("选择此文件夹");

                if (!string.IsNullOrWhiteSpace(initialPath))
                {
                    try
                    {
                        SHCreateItemFromParsingName(initialPath.Trim(), IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem initialItem);
                        if (initialItem != null)
                        {
                            dialog.SetFolder(initialItem);
                        }
                    }
                    catch { }
                }

                IntPtr ownerHandle = IntPtr.Zero;
                if (owner != null)
                {
                    ownerHandle = new WindowInteropHelper(owner).Handle;
                }

                int hr = dialog.Show(ownerHandle);
                if (hr != 0) return null;

                dialog.GetResult(out IShellItem result);
                return GetShellItemPath(result);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (dialog != null && Marshal.IsComObject(dialog))
                {
                    try { Marshal.FinalReleaseComObject(dialog); } catch { }
                }
            }
        }

        private static string GetShellItemPath(IShellItem item)
        {
            if (item == null) return null;

            string path = TryGetDisplayName(item, SIGDN_FILESYSPATH);
            if (!string.IsNullOrWhiteSpace(path)) return path;

            path = TryGetDisplayName(item, SIGDN_URL);
            if (!string.IsNullOrWhiteSpace(path)) return path;

            return TryGetDisplayName(item, SIGDN_DESKTOPABSOLUTEPARSING);
        }

        private static string TryGetDisplayName(IShellItem item, uint sigdn)
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                item.GetDisplayName(sigdn, out pointer);
                if (pointer == IntPtr.Zero) return null;
                return Marshal.PtrToStringUni(pointer);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (pointer != IntPtr.Zero)
                {
                    try { Marshal.FreeCoTaskMem(pointer); } catch { }
                }
            }
        }
    }
}