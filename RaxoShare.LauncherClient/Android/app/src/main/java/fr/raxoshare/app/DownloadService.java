package fr.raxoshare.app;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.IBinder;
import android.provider.DocumentsContract;
import android.text.format.Formatter;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicInteger;
import javax.net.ssl.HttpsURLConnection;

/** Enregistre un jeu en zip, même application fermée. Le gestionnaire d'Android refuserait le certificat du serveur. */
public class DownloadService extends Service
{
    static final String URL = "url";
    static final String NAME = "name";
    static final String COOKIE = "cookie";
    static final String PIN = "pin";
    static final String STOP = "stop";
    private static final int ONGOING = 1;
    private final ExecutorService queue = Executors.newSingleThreadExecutor();
    private final AtomicInteger waiting = new AtomicInteger();
    private volatile boolean stopped;
    private NotificationManager notifications;

    @Override
    public IBinder onBind(Intent i)
    {
        return null;
    }

    @Override
    public void onCreate()
    {
        notifications = getSystemService(NotificationManager.class);
        notifications.createNotificationChannel(
                new NotificationChannel("zip", "Téléchargements", NotificationManager.IMPORTANCE_LOW));
    }

    @Override
    public int onStartCommand(Intent i, int flags, int id)
    {
        if (STOP.equals(i.getAction()))
        {
            stopped = true;
            stopSelf();
            return START_NOT_STICKY;
        }

        String name = i.getStringExtra(NAME);
        startForeground(ONGOING, progress(name, "En attente"), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC);
        waiting.incrementAndGet();
        queue.execute(() ->
        {
            String result;

            try
            {
                copy(i, name);
                result = "Téléchargement terminé";
            }
            catch (Exception e)
            {
                // Un zip incomplet est inutilisable.
                try
                {
                    DocumentsContract.deleteDocument(getContentResolver(), i.getData());
                }
                catch (Exception ignored)
                {
                    // déjà retiré
                }

                result = stopped ? "Téléchargement annulé" : "Échec : " + e.getMessage();
            }

            notifications.notify(name, ONGOING, base(name, result).setAutoCancel(true).build());

            if (waiting.decrementAndGet() == 0)
            {
                stopSelf();
            }
        });

        return START_NOT_STICKY;
    }

    private void copy(Intent i, String name) throws IOException
    {
        if (stopped)
        {
            throw new IOException();
        }

        HttpsURLConnection c = Trust.open(i.getStringExtra(URL), i.getStringExtra(PIN));
        c.setRequestProperty("Cookie", i.getStringExtra(COOKIE));

        try
        {
            if (c.getResponseCode() != 200)
            {
                throw new IOException("le serveur a répondu " + c.getResponseCode() + ".");
            }

            try (InputStream in = c.getInputStream();
                 OutputStream out = getContentResolver().openOutputStream(i.getData(), "w"))
            {
                byte[] buffer = new byte[1 << 17];
                long total = 0;
                long shown = 0;

                for (int n; (n = in.read(buffer)) > 0;)
                {
                    if (stopped)
                    {
                        throw new IOException();
                    }

                    out.write(buffer, 0, n);
                    total += n;
                    long now = System.currentTimeMillis();

                    if (now - shown < 1000)
                    {
                        continue;
                    }

                    shown = now;
                    notifications.notify(ONGOING, progress(name, Formatter.formatFileSize(this, total) + " reçus"));
                }
            }
        }
        finally
        {
            c.disconnect();
        }
    }

    private Notification.Builder base(String title, String text)
    {
        PendingIntent open =
                PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this, "zip")
                .setSmallIcon(R.drawable.telechargement)
                .setColor(0xFFFF6A45)
                .setContentTitle(title)
                .setContentText(text)
                .setContentIntent(open);
    }

    private Notification progress(String name, String text)
    {
        PendingIntent stop = PendingIntent.getService(this, 1, new Intent(this, DownloadService.class).setAction(STOP),
                                                      PendingIntent.FLAG_IMMUTABLE);
        return base(name, text)
                .setOngoing(true)
                .setProgress(0, 0, true)
                .addAction(new Notification.Action.Builder(null, "Annuler", stop).build())
                .build();
    }

    /** Android limite la durée des transferts en arrière-plan. */
    @Override
    public void onTimeout(int startId, int type)
    {
        stopped = true;
        stopSelf();
    }

    @Override
    public void onDestroy()
    {
        stopped = true;
        queue.shutdown();
    }
}
