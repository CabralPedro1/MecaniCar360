using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

public static class E2ESafeCopy
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle h,int kind,out TagInfo info,uint size);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder path,uint size,uint flags);
    [StructLayout(LayoutKind.Sequential)] struct TagInfo { public uint Attributes; public uint Tag; }

    public static bool AllowedTag(uint tag) { return tag==0 || (tag & 0xFFFF0FFFu)==0x9000001Au; }
    static string Full(string path) { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); }
    static Exception Rejected(string root,string path,uint tag) {
        return new InvalidOperationException("Origen rechazado; root="+root+"; element="+path+"; tag=0x"+tag.ToString("X8"));
    }
    static SafeFileHandle Open(string path,uint access,uint share,uint flags) {
        var h=CreateFile(path,access,share,IntPtr.Zero,3,flags,IntPtr.Zero);
        if(h.IsInvalid){h.Dispose();throw new Win32Exception(Marshal.GetLastWin32Error(),"No se pudo abrir origen: "+path);}
        return h;
    }
    public static uint Tag(string path) {
        using(var h=Open(path,0,7,0x02200000)) {
            TagInfo info;
            if(!GetFileInformationByHandleEx(h,9,out info,8))throw new Win32Exception(Marshal.GetLastWin32Error());
            return (info.Attributes & 0x400)!=0 ? info.Tag : 0;
        }
    }
    static string Final(SafeFileHandle h) {
        var b=new StringBuilder(32768);
        uint n=GetFinalPathNameByHandle(h,b,(uint)b.Capacity,0);
        if(n==0 || n>=b.Capacity)throw new Win32Exception(Marshal.GetLastWin32Error());
        var s=b.ToString();
        if(s.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("UNC no autorizado");
        if(s.StartsWith(@"\\?\",StringComparison.Ordinal))s=s.Substring(4);
        return Full(s);
    }
    public static void Validate(string root,string path,bool allowCloud) {
        root=Full(root);path=Full(path);
        if(!path.Equals(root,StringComparison.OrdinalIgnoreCase) &&
           !path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Origen fuera de raiz autorizada: "+path);
        // Check every ancestor, not only the final entry; never follow an unknown redirect.
        string current=path;
        while(!String.IsNullOrEmpty(current)) {
            uint tag=Tag(current);
            if(tag!=0 && (!allowCloud || !AllowedTag(tag)))throw Rejected(root,current,tag);
            var next=Path.GetDirectoryName(current); if(String.IsNullOrEmpty(next))break; current=next;
        }
        using(var h=Open(path,0,7,0x02000000))
            if(!Final(h).Equals(path,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Ruta final fuera del origen esperado: "+path);
    }
    public static string[] Files(string root) {
        root=Full(root);Validate(root,root,true);
        var files=new List<string>();var pending=new Stack<string>();pending.Push(root);
        while(pending.Count!=0) {
            string dir=pending.Pop();Validate(root,dir,true);
            foreach(string item in Directory.EnumerateFileSystemEntries(dir)) {
                string name=Path.GetFileName(item);
                if(name==".git" || name==".svn" || name==".hg")continue;
                Validate(root,item,true);
                if((File.GetAttributes(item)&FileAttributes.Directory)!=0)pending.Push(item);
                else files.Add(item);
            }
        }
        files.Sort(StringComparer.OrdinalIgnoreCase);return files.ToArray();
    }
    public static void Copy(string root,string source,string destination) {
        Validate(root,source,true);
        var parent=Path.GetDirectoryName(Path.GetFullPath(destination)); if(String.IsNullOrEmpty(parent))throw new ArgumentException("Destino sin directorio padre.","destination");
        // Caller creates only new destination directories; no reparse points allowed there.
        Validate(parent,parent,false);
        using(var h=Open(source,0x80000000,1,0)) {
            if(!Final(h).Equals(Full(source),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Origen redirigido durante apertura: "+source);
            using(var input=new FileStream(h,FileAccess.Read))
            using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            using(var sha=SHA256.Create()) {
                input.CopyTo(output);output.Flush();input.Position=0;output.Position=0;
                var a=sha.ComputeHash(input);var b=sha.ComputeHash(output);
                if(input.Length!=output.Length || !Convert.ToBase64String(a).Equals(Convert.ToBase64String(b),StringComparison.Ordinal))
                    throw new InvalidOperationException("Copia diferente: "+source);
            }
        }
        if(Tag(destination)!=0)throw new InvalidOperationException("Destino no materializado: "+destination);
    }
}