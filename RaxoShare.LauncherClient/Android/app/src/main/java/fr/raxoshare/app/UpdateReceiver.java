package fr.raxoshare.app;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInstaller;
import android.widget.Toast;

/** Réponse d'Android à une mise à jour : demander l'accord de l'utilisateur, ou expliquer l'échec. */
public class UpdateReceiver extends BroadcastReceiver
{
    @SuppressWarnings("deprecation")
    @Override
    public void onReceive(Context context, Intent intent)
    {
        int status = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);

        if (status == PackageInstaller.STATUS_PENDING_USER_ACTION)
        {
            Intent question = intent.getParcelableExtra(Intent.EXTRA_INTENT);

            if (question != null)
            {
                context.startActivity(question.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            }
        }
        else if (status != PackageInstaller.STATUS_SUCCESS && status != PackageInstaller.STATUS_FAILURE_ABORTED)
        {
            Toast.makeText(context, "Android a refusé la mise à jour.", Toast.LENGTH_LONG).show();
        }
    }
}
