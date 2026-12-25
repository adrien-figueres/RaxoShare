package fr.raxoshare.app;

import java.io.IOException;
import java.net.URI;
import java.net.URISyntaxException;
import java.net.URL;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLException;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

/** Même règle que le launcher : certificat reconnu par le système, ou égal à l'empreinte vérifiée par l'utilisateur. */
final class Trust
{
    private Trust()
    {
    }

    static String fingerprint(X509Certificate cert)
    {
        try
        {
            StringBuilder s = new StringBuilder();

            for (byte b : MessageDigest.getInstance("SHA-256").digest(cert.getEncoded()))
            {
                s.append(s.length() == 0 ? "" : ":").append(String.format("%02X", b));
            }

            return s.toString();
        }
        catch (GeneralSecurityException e)
        {
            throw new IllegalStateException(e);
        }
    }

    /** « 192.168.1.14 » devient « https://192.168.1.14:8443 ». */
    static String parseAddress(String text)
    {
        String t = text.trim();

        if (!t.contains("://"))
        {
            t = "https://" + t;

            if (!t.substring(8).contains(":"))
            {
                t += ":8443";
            }
        }

        try
        {
            URI u = new URI(t);

            if ("https".equals(u.getScheme()) && u.getHost() != null)
            {
                return "https://" + u.getHost() + (u.getPort() > 0 ? ":" + u.getPort() : "");
            }
        }
        catch (URISyntaxException e)
        {
            // message ci-dessous
        }

        throw new IllegalArgumentException("Adresse invalide. Exemple : 192.168.1.14");
    }

    /** Ouvre une connexion ; l'empreinte est nulle si le certificat est reconnu par le système. */
    static HttpsURLConnection open(String url, String fingerprint) throws IOException
    {
        HttpsURLConnection c = (HttpsURLConnection) new URL(url).openConnection();
        c.setConnectTimeout(8000);
        c.setReadTimeout(30000);
        c.setInstanceFollowRedirects(false);

        if (fingerprint != null)
        {
            accept(c, cert ->
            {
                if (!fingerprint(cert).equals(fingerprint))
                {
                    throw new CertificateException("Certificat différent de celui vérifié.");
                }
            });
        }

        return c;
    }

    /** Empreinte à faire vérifier, ou null si le système reconnaît déjà le certificat. Aucune donnée confidentielle n'est envoyée. */
    static String probe(String server) throws IOException
    {
        HttpsURLConnection known = open(server + "/health", null);

        try
        {
            known.getResponseCode();
            return null;
        }
        catch (SSLException e)
        {
            // certificat non reconnu : le relever
        }
        finally
        {
            known.disconnect();
        }

        String[] seen = new String[1];
        HttpsURLConnection c = open(server + "/health", null);
        accept(c, cert -> seen[0] = fingerprint(cert));

        try
        {
            c.getResponseCode();
        }
        finally
        {
            c.disconnect();
        }

        if (seen[0] == null)
        {
            throw new IOException("Certificat illisible.");
        }

        return seen[0];
    }

    private interface Check
    {
        void run(X509Certificate cert) throws CertificateException;
    }

    private static void accept(HttpsURLConnection c, Check check) throws IOException
    {
        TrustManager pinned = new X509TrustManager()
        {
            @Override
            public void checkClientTrusted(X509Certificate[] chain, String type) throws CertificateException
            {
                throw new CertificateException();
            }

            @Override
            public void checkServerTrusted(X509Certificate[] chain, String type) throws CertificateException
            {
                check.run(chain[0]);
            }

            @Override
            public X509Certificate[] getAcceptedIssuers()
            {
                return new X509Certificate[0];
            }
        };

        try
        {
            SSLContext ssl = SSLContext.getInstance("TLS");
            ssl.init(null, new TrustManager[] {pinned}, null);
            c.setSSLSocketFactory(ssl.getSocketFactory());
        }
        catch (GeneralSecurityException e)
        {
            throw new IOException(e);
        }

        // L'empreinte identifie déjà le serveur, quelle que soit l'adresse utilisée pour le joindre.
        c.setHostnameVerifier((host, session) -> true);
    }
}
