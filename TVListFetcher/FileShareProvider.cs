using Android.Content;
using Android.Database;
using Android.OS;
using System.Text.RegularExpressions;
using TVListFetcher.Core;

namespace TVListFetcher
{
    /// <summary>
    /// 保存したプレイリストと更新用 apk を、他のアプリ（プレイヤー・インストーラー）へ
    /// content:// の形で読み取り専用で渡すための仕組み。
    ///   content://io.github.posn973.tvlistfetcher.files/playlist/japan.m3u8
    ///   content://io.github.posn973.tvlistfetcher.files/update/TVListFetcher-1.0.1.apk
    /// </summary>
    [ContentProvider(new[] { Authority },
        Name = "io.github.posn973.tvlistfetcher.FileShareProvider",
        Exported = false,
        GrantUriPermissions = true)]
    public class FileShareProvider : ContentProvider
    {
        public const string Authority = "io.github.posn973.tvlistfetcher.files";
        public const string PlaylistMime = "audio/x-mpegurl";
        public const string ApkMime = "application/vnd.android.package-archive";

        private static readonly Regex SafeName = new(@"^[A-Za-z0-9_\-\.]+$");

        public static Android.Net.Uri PlaylistUri(string key) =>
            Android.Net.Uri.Parse($"content://{Authority}/playlist/{PlaylistStore.FileNameFor(key)}")!;

        public static Android.Net.Uri UpdateUri(string fileName) =>
            Android.Net.Uri.Parse($"content://{Authority}/update/{fileName}")!;

        public static string UpdateDir(Context ctx) => Path.Combine(ctx.CacheDir!.AbsolutePath, "update");

        public override bool OnCreate() => true;

        private string? Resolve(Android.Net.Uri uri)
        {
            var segs = uri.PathSegments;
            if (segs == null || segs.Count != 2) return null;
            var name = segs[1];
            if (!SafeName.IsMatch(name) || name.Contains("..")) return null;
            var ctx = Context!;
            return segs[0] switch
            {
                "playlist" => Path.Combine(ctx.FilesDir!.AbsolutePath, "playlists", name),
                "update" => Path.Combine(UpdateDir(ctx), name),
                _ => null,
            };
        }

        public override ParcelFileDescriptor? OpenFile(Android.Net.Uri uri, string mode)
        {
            var path = Resolve(uri);
            if (path == null || !File.Exists(path)) throw new Java.IO.FileNotFoundException(uri.ToString());
            return ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly);
        }

        public override string? GetType(Android.Net.Uri uri)
        {
            var segs = uri.PathSegments;
            if (segs == null || segs.Count < 1) return null;
            return segs[0] == "update" ? ApkMime : PlaylistMime;
        }

        public override ICursor? Query(Android.Net.Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
        {
            var path = Resolve(uri);
            if (path == null || !File.Exists(path)) return null;
            var cols = new[] { "_display_name", "_size" }; // OpenableColumns
            var cursor = new MatrixCursor(cols, 1);
            cursor.AddRow(new Java.Lang.Object[] { new Java.Lang.String(Path.GetFileName(path)), new Java.Lang.Long(new FileInfo(path).Length) });
            return cursor;
        }

        public override Android.Net.Uri? Insert(Android.Net.Uri uri, ContentValues? values) => null;
        public override int Delete(Android.Net.Uri uri, string? selection, string[]? selectionArgs) => 0;
        public override int Update(Android.Net.Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
    }
}
