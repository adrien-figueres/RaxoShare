package fr.raxoshare.app;

import android.app.Activity;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInstaller;
import android.content.pm.PackageManager;
import android.os.Build;
import android.widget.Toast;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.concurrent.atomic.AtomicBoolean;
import javax.net.ssl.HttpsURLConnection;

/** Mise à jour de l'app depuis le serveur. Android vérifie que le nouvel apk est signé avec la même clé. */
final class AppUpdate
{
    static final String PATH = "/download/android";
    private static final AtomicBoolean running = new AtomicBoolean();

    private AppUpdate()
    {
    }

    static String version(Context context)
    {
        try
        {
            return context.getPackageManager().getPackageInfo(context.getPackageName(), 0).versionName;
        }
        catch (PackageManager.NameNotFoundException e)
        {
            throw new IllegalStateException(e);
        }
    }

    static void start(Activity activity, String url, String pin)
    {
        if (!running.compareAndSet(false, true))
        {
            return;
        }

        Context context = activity.getApplicationContext();
        Toast.makeText(context, "Téléchargement de la mise à jour…", Toast.LENGTH_LONG).show();

        new Thread(() ->
        {
            try
            {
                install(context, url, pin);
            }
            catch (IOException | RuntimeException e)
            {
                String message = "Mise à jour impossible : " + e.getMessage();
                context.getMainExecutor().execute(
                        () -> Toast.makeText(context, message, Toast.LENGTH_LONG).show());
            }
            finally
            {
                running.set(false);
            }
        }).start();
    }

    private static void install(Context context, String url, String pin) throws IOException
    {
        PackageInstaller installer = context.getPackageManager().getPackageInstaller();
        PackageInstaller.SessionParams params =
                new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);
        params.setAppPackageName(context.getPackageName());
        int id = installer.createSession(params);

        try (PackageInstaller.Session session = installer.openSession(id))
        {
            download(session, url, pin);
            session.commit(result(context, id).getIntentSender());
        }
        catch (IOException | RuntimeException e)
        {
            installer.abandonSession(id);
            throw e;
        }
    }

    private static void download(PackageInstaller.Session session, String url, String pin) throws IOException
    {
        HttpsURLConnection connection = Trust.open(url, pin);

        try
        {
            if (connection.getResponseCode() != 200)
            {
                throw new IOException("le serveur a répondu " + connection.getResponseCode() + ".");
            }

            try (InputStream in = connection.getInputStream();
                 OutputStream out = session.openWrite("RaxoShare.apk", 0, -1))
            {
                byte[] buffer = new byte[1 << 16];

                for (int n; (n = in.read(buffer)) > 0;)
                {
                    out.write(buffer, 0, n);
                }

                session.fsync(out);
            }
        }
        finally
        {
            connection.disconnect();
        }
    }

    /** Android complète cette réponse : elle doit donc être modifiable. */
    private static PendingIntent result(Context context, int id)
    {
        int flags = PendingIntent.FLAG_UPDATE_CURRENT;

        if (Build.VERSION.SDK_INT >= 31)
        {
            flags |= PendingIntent.FLAG_MUTABLE;
        }

        return PendingIntent.getBroadcast(context, id, new Intent(context, UpdateReceiver.class), flags);
    }
}
