package com.dtron.snippet;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.ImageDecoder;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;

import java.io.File;
import java.io.FileInputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/** Settings, and saving pictures / videos to the gallery (Pictures › Sozin Snippets, Movies › Sozin Snippets). */
final class Store {
    static final String FOLDER = "Sozin Snippets";

    /** The last capture, handed between screens (too big for an Intent). */
    static Bitmap shot;
    static Uri shotUri;

    static SharedPreferences prefs(Context c) { return c.getSharedPreferences("settings", Context.MODE_PRIVATE); }
    static boolean flag(Context c, String k, boolean def) { return prefs(c).getBoolean(k, def); }
    static void setFlag(Context c, String k, boolean v) { prefs(c).edit().putBoolean(k, v).apply(); }
    static String str(Context c, String k, String def) { return prefs(c).getString(k, def); }
    static void setStr(Context c, String k, String v) { prefs(c).edit().putString(k, v).apply(); }
    static int num(Context c, String k, int def) { return prefs(c).getInt(k, def); }
    static void setNum(Context c, String k, int v) { prefs(c).edit().putInt(k, v).apply(); }

    static String stamp() { return new SimpleDateFormat("yyyy-MM-dd HHmmss", Locale.US).format(new Date()); }

    /** Saves a PNG into Pictures › Sozin Snippets; returns its content uri (null on failure). */
    static Uri savePicture(Context c, Bitmap b, String name) {
        try {
            ContentResolver cr = c.getContentResolver();
            ContentValues v = new ContentValues();
            v.put(MediaStore.Images.Media.DISPLAY_NAME, name + ".png");
            v.put(MediaStore.Images.Media.MIME_TYPE, "image/png");
            if (Build.VERSION.SDK_INT >= 29) {
                v.put(MediaStore.Images.Media.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/" + FOLDER);
                v.put(MediaStore.Images.Media.IS_PENDING, 1);
            } else {
                File dir = new File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_PICTURES), FOLDER);
                dir.mkdirs();
                v.put(MediaStore.Images.Media.DATA, new File(dir, name + ".png").getAbsolutePath());
            }
            Uri u = cr.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, v);
            if (u == null) return null;
            OutputStream os = cr.openOutputStream(u);
            b.compress(Bitmap.CompressFormat.PNG, 100, os);
            os.close();
            if (Build.VERSION.SDK_INT >= 29) {
                ContentValues done = new ContentValues();
                done.put(MediaStore.Images.Media.IS_PENDING, 0);
                cr.update(u, done, null, null);
            }
            return u;
        } catch (Exception e) {
            return null;
        }
    }

    /** Copies a finished recording into Movies › Sozin Snippets; returns its uri. */
    static Uri saveVideo(Context c, File f, String name) {
        try {
            ContentResolver cr = c.getContentResolver();
            ContentValues v = new ContentValues();
            v.put(MediaStore.Video.Media.DISPLAY_NAME, name + ".mp4");
            v.put(MediaStore.Video.Media.MIME_TYPE, "video/mp4");
            if (Build.VERSION.SDK_INT >= 29) {
                v.put(MediaStore.Video.Media.RELATIVE_PATH, Environment.DIRECTORY_MOVIES + "/" + FOLDER);
                v.put(MediaStore.Video.Media.IS_PENDING, 1);
            } else {
                File dir = new File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_MOVIES), FOLDER);
                dir.mkdirs();
                v.put(MediaStore.Video.Media.DATA, new File(dir, name + ".mp4").getAbsolutePath());
            }
            Uri u = cr.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, v);
            if (u == null) return null;
            copy(new FileInputStream(f), cr.openOutputStream(u));
            if (Build.VERSION.SDK_INT >= 29) {
                ContentValues done = new ContentValues();
                done.put(MediaStore.Video.Media.IS_PENDING, 0);
                cr.update(u, done, null, null);
            }
            return u;
        } catch (Exception e) {
            return null;
        }
    }

    static void copy(InputStream in, OutputStream out) throws java.io.IOException {
        byte[] buf = new byte[1 << 16];
        int n;
        try {
            while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
        } finally {
            try { in.close(); } catch (Exception ignored) { }
            try { out.close(); } catch (Exception ignored) { }
        }
    }

    /** Loads a picture as a mutable ARGB bitmap, scaled down if it is huge (keeps the editor fast). */
    static Bitmap load(Context c, Uri u) {
        try {
            Bitmap b;
            if (Build.VERSION.SDK_INT >= 28) {
                ImageDecoder.Source src = ImageDecoder.createSource(c.getContentResolver(), u);
                b = ImageDecoder.decodeBitmap(src, new ImageDecoder.OnHeaderDecodedListener() {
                    @Override public void onHeaderDecoded(ImageDecoder d, ImageDecoder.ImageInfo info, ImageDecoder.Source s) {
                        d.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE);
                        d.setMutableRequired(true);
                        int w = info.getSize().getWidth(), h = info.getSize().getHeight(), big = Math.max(w, h);
                        if (big > 4096) d.setTargetSize(w * 4096 / big, h * 4096 / big);
                    }
                });
            } else {
                InputStream in = c.getContentResolver().openInputStream(u);
                b = BitmapFactory.decodeStream(in);
                in.close();
            }
            if (b == null) return null;
            return b.getConfig() == Bitmap.Config.ARGB_8888 && b.isMutable() ? b : b.copy(Bitmap.Config.ARGB_8888, true);
        } catch (Exception e) {
            return null;
        }
    }
}
