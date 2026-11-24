// A picture from the phone for the player's profile, through Android's own photo picker: the player chooses one
// picture and only that picture is shared with the game, so the game needs no permission to read the phone's
// photos (Google Play's photo and video permissions policy). Older phones without the picker get the system's
// "choose an image" screen, which also needs no permission.
//
// The picture is turned upright, cut to a square, made small (320 x 320) and saved again as a JPEG, which leaves
// out everything else the file carried (where it was taken, the camera, the date). It goes back to the game as
// UnitySendMessage("Board Battles", "OnPhotoPicked", base64) ("" when the player cancelled, "error" when it failed).
package com.ahwa.extras;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Matrix;
import android.media.ExifInterface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.ext.SdkExtensions;
import android.provider.MediaStore;
import android.util.Base64;

import com.unity3d.player.UnityPlayer;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;

public class BBPhotoPick extends Activity {
    static final int PICK = 7301;
    static final int SIZE = 320;

    /** Opens the picker (from C#: Growth.PickPhoto). */
    public static void pick(final Activity activity) {
        activity.runOnUiThread(() -> {
            try { activity.startActivity(new Intent(activity, BBPhotoPick.class)); }
            catch (Throwable e) { send("error"); }
        });
    }

    static void send(String value) { try { UnityPlayer.UnitySendMessage("Board Battles", "OnPhotoPicked", value); } catch (Throwable ignored) { } }

    static boolean hasPicker() {
        if (Build.VERSION.SDK_INT >= 33) return true;
        if (Build.VERSION.SDK_INT >= 30) { try { return SdkExtensions.getExtensionVersion(Build.VERSION_CODES.R) >= 2; } catch (Throwable ignored) { } }
        return false;
    }

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        if (saved != null) return;   // coming back after the system closed us: the result still arrives
        try {
            Intent i;
            if (hasPicker()) { i = new Intent(MediaStore.ACTION_PICK_IMAGES); i.setType("image/*"); }
            else { i = new Intent(Intent.ACTION_GET_CONTENT); i.setType("image/*"); i.addCategory(Intent.CATEGORY_OPENABLE); }
            startActivityForResult(i, PICK);
        } catch (Throwable e) { send("error"); finish(); }
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request != PICK) return;
        final Uri uri = result == RESULT_OK && data != null ? data.getData() : null;
        if (uri == null) { send(""); finish(); return; }
        // the work off the screen's thread; the game hears back when it's done
        new Thread(() -> {
            String out;
            try { out = squareJpeg(uri); } catch (Throwable e) { out = "error"; }
            send(out);
        }).start();
        finish();
    }

    String squareJpeg(Uri uri) throws Exception {
        // how big it is, then read it no bigger than needed
        BitmapFactory.Options o = new BitmapFactory.Options();
        o.inJustDecodeBounds = true;
        try (InputStream in = getContentResolver().openInputStream(uri)) { BitmapFactory.decodeStream(in, null, o); }
        if (o.outWidth <= 0 || o.outHeight <= 0) return "error";
        int sample = 1;
        while (Math.min(o.outWidth, o.outHeight) / (sample * 2) >= SIZE) sample *= 2;
        BitmapFactory.Options r = new BitmapFactory.Options();
        r.inSampleSize = sample;
        Bitmap b;
        try (InputStream in = getContentResolver().openInputStream(uri)) { b = BitmapFactory.decodeStream(in, null, r); }
        if (b == null) return "error";
        // upright, as the camera held it
        int turn = 0;
        try (InputStream in = getContentResolver().openInputStream(uri)) {
            int ori = new ExifInterface(in).getAttributeInt(ExifInterface.TAG_ORIENTATION, ExifInterface.ORIENTATION_NORMAL);
            turn = ori == ExifInterface.ORIENTATION_ROTATE_90 ? 90 : ori == ExifInterface.ORIENTATION_ROTATE_180 ? 180 : ori == ExifInterface.ORIENTATION_ROTATE_270 ? 270 : 0;
        } catch (Throwable ignored) { }
        // the middle square, turned and made SIZE x SIZE
        int side = Math.min(b.getWidth(), b.getHeight());
        Matrix m = new Matrix();
        float k = (float) SIZE / side;
        m.postScale(k, k);
        if (turn != 0) m.postRotate(turn);
        Bitmap sq = Bitmap.createBitmap(b, (b.getWidth() - side) / 2, (b.getHeight() - side) / 2, side, side, m, true);
        // a new JPEG (nothing of the old file comes along), small enough to send
        byte[] bytes = null;
        for (int q = 85; q >= 50; q -= 10) {
            ByteArrayOutputStream bo = new ByteArrayOutputStream();
            sq.compress(Bitmap.CompressFormat.JPEG, q, bo);
            bytes = bo.toByteArray();
            if (bytes.length <= 30_000) break;
        }
        return Base64.encodeToString(bytes, Base64.NO_WRAP);
    }
}
