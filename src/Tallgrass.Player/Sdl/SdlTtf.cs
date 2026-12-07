using System.Runtime.InteropServices;

namespace Tallgrass.Player.Sdl;

/// <summary>
/// Task V115-13f: the small SDL3_ttf 3.2.2 surface the pause menu needs (fonts, a renderer text engine and cached TTF_Text
/// objects). Signatures confirmed via Context7 (/libsdl-org/sdlwiki); the DLL is fetched by tools\win\get-sdl3-ttf.ps1 and pinned
/// in tools/DOWNLOADS.md. Point sizes are at 72 dpi, so ptsize = pixels. Every caller must survive DllNotFoundException
/// (Linux builds and a missing DLL fall back to SDL's debug font, see UiPainter).
/// </summary>
internal static unsafe partial class SdlTtf
{
    private const string Lib = "SDL3_ttf";

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool TTF_Init();

    [LibraryImport(Lib)]
    public static partial void TTF_Quit();

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint TTF_OpenFont(string file, float ptsize);

    [LibraryImport(Lib)]
    public static partial void TTF_CloseFont(nint font);

    [LibraryImport(Lib)]
    public static partial int TTF_GetFontHeight(nint font);

    [LibraryImport(Lib)]
    public static partial nint TTF_CreateRendererTextEngine(nint renderer);

    [LibraryImport(Lib)]
    public static partial void TTF_DestroyRendererTextEngine(nint engine);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint TTF_CreateText(nint engine, nint font, string text, nuint length);

    [LibraryImport(Lib)]
    public static partial void TTF_DestroyText(nint text);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool TTF_SetTextColor(nint text, byte r, byte g, byte b, byte a);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool TTF_GetTextSize(nint text, out int w, out int h);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool TTF_DrawRendererText(nint text, float x, float y);
}
