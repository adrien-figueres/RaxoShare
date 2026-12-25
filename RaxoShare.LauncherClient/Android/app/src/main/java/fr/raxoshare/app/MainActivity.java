package fr.raxoshare.app;

import android.Manifest;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.net.http.SslError;
import android.os.Build;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.inputmethod.EditorInfo;
import android.webkit.CookieManager;
import android.webkit.SslErrorHandler;
import android.webkit.URLUtil;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.net.URLDecoder;
import java.security.cert.X509Certificate;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Choix et vérification du serveur, puis l'interface web de RaxoShare en plein écran. */
public class MainActivity extends Activity
{
    private static final int BG = 0xFF101816;
    private static final int PANEL = 0xFF1A2522;
    private static final int FIELD = 0xFF0B1210;
    private static final int INK = 0xFFE8EFEC;
    private static final int MUTED = 0xFF9AABA5;
    private static final int ACCENT = 0xFFFF6A45;
    private static final int PICK_FILE = 1;
    private static final int SAVE_ZIP = 2;

    private SharedPreferences settings;
    private FrameLayout root;
    private WebView web;
    private ValueCallback<Uri[]> picking;
    private Intent download;

    @Override
    protected void onCreate(Bundle state)
    {
        super.onCreate(state);
        settings = getSharedPreferences("serveur", MODE_PRIVATE);
        root = new FrameLayout(this);
        root.setBackgroundColor(BG);
        root.setOnApplyWindowInsetsListener((v, insets) ->
        {
            if (Build.VERSION.SDK_INT >= 30)
            {
                android.graphics.Insets i = insets.getInsets(
                        WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                v.setPadding(i.left, i.top, i.right, i.bottom);
                return WindowInsets.CONSUMED;
            }

            v.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(),
                         insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom());
            return insets.consumeSystemWindowInsets();
        });

        setContentView(root);

        if (Build.VERSION.SDK_INT >= 33)
        {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(0, this::back);
        }

        if (server() == null || isServerRequest(getIntent()))
        {
            askServer(null);
        }
        else
        {
            openApp();
        }
    }

    private static boolean isServerRequest(Intent i)
    {
        return "fr.raxoshare.app.SERVEUR".equals(i.getAction());
    }

    @Override
    protected void onNewIntent(Intent i)
    {
        super.onNewIntent(i);

        if (isServerRequest(i))
        {
            askServer(null);
        }
    }

    private String server()
    {
        return settings.getString("adresse", null);
    }

    private String pin()
    {
        return settings.getString("empreinte", null);
    }

    private void back()
    {
        if (web != null && web.canGoBack())
        {
            web.goBack();
        }
        else if (web == null && server() != null)
        {
            openApp();
        }
        else
        {
            moveTaskToBack(true);
        }
    }

    @SuppressWarnings("deprecation")
    @Override
    public void onBackPressed()
    {
        back();
    }

    @Override
    protected void onPause()
    {
        super.onPause();

        if (web != null)
        {
            web.onPause();
        }

        CookieManager.getInstance().flush();
    }

    @Override
    protected void onResume()
    {
        super.onResume();

        if (web != null)
        {
            web.onResume();
        }
    }

    @Override
    protected void onDestroy()
    {
        closeWeb();
        super.onDestroy();
    }

    private void closeWeb()
    {
        if (web == null)
        {
            return;
        }

        root.removeView(web);
        web.destroy();
        web = null;
    }

    // ---------- écrans natifs ----------
    private int dp(float v)
    {
        return Math.round(v * getResources().getDisplayMetrics().density);
    }

    private TextView text(String value, int size, int color)
    {
        TextView t = new TextView(this);
        t.setText(value);
        t.setTextSize(size);
        t.setTextColor(color);
        t.setLineSpacing(0, 1.15f);
        return t;
    }

    private GradientDrawable box(int color, int stroke)
    {
        GradientDrawable g = new GradientDrawable();
        g.setColor(color);
        g.setCornerRadius(dp(12));

        if (stroke != 0)
        {
            g.setStroke(dp(1), stroke);
        }

        return g;
    }

    private TextView button(String label, boolean main, Runnable click)
    {
        TextView b = text(label, 17, main ? 0xFF1D0903 : INK);
        b.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        b.setGravity(Gravity.CENTER);
        b.setMinHeight(dp(54));
        b.setBackground(new android.graphics.drawable.RippleDrawable(
                android.content.res.ColorStateList.valueOf(0x40FFFFFF), box(main ? ACCENT : 0xFF37433F, 0), null));
        b.setFocusable(true);
        b.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            public void onInitializeAccessibilityNodeInfo(View v, android.view.accessibility.AccessibilityNodeInfo i)
            {
                super.onInitializeAccessibilityNodeInfo(v, i);
                i.setClassName("android.widget.Button");
            }
        });

        b.setOnClickListener(v -> click.run());
        return b;
    }

    /** Affiche un écran : logo, titre, puis les éléments les uns sous les autres. */
    private void show(String title, View... items)
    {
        closeWeb();
        root.removeAllViews();
        root.addView(new Wall(this));
        LinearLayout column = new LinearLayout(this);
        column.setOrientation(LinearLayout.VERTICAL);
        column.setPadding(dp(28), dp(40), dp(28), dp(40));
        ImageView logo = new ImageView(this);
        logo.setImageResource(R.drawable.logo);
        column.addView(logo, new LinearLayout.LayoutParams(dp(58), dp(72)));
        TextView head = text(title, 38, INK);
        head.setTypeface(Typeface.create("sans-serif-condensed", Typeface.BOLD));
        head.setAccessibilityHeading(true);
        add(column, head, 28);

        for (View v : items)
        {
            add(column, v, 16);
        }

        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        FrameLayout center = new FrameLayout(this);
        int width = Math.min(getResources().getDisplayMetrics().widthPixels, dp(520));
        center.addView(column,
                       new FrameLayout.LayoutParams(width, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.CENTER));
        scroll.addView(center);
        root.addView(scroll);
        column.setAlpha(0);
        column.setTranslationY(dp(24));
        column.animate().alpha(1).translationY(0).setDuration(320).start();
    }

    private void add(LinearLayout column, View v, int top)
    {
        LinearLayout.LayoutParams p =
                new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        p.topMargin = dp(top);
        column.addView(v, p);
    }

    /** Les boucles du logo, comme le fond d'écran du launcher et du site. */
    private static final class Wall extends View
    {
        private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);

        Wall(Activity a)
        {
            super(a);
            paint.setStyle(Paint.Style.STROKE);
        }

        @Override
        protected void onDraw(Canvas c)
        {
            float u = Math.max(getWidth(), getHeight()) / 100f;
            paint.setStrokeWidth(u * 4.5f);

            for (int i = 0; i < 6; i++)
            {
                paint.setColor(ACCENT);
                paint.setAlpha(Math.round(255 * (.2f - i * .028f)));
                c.drawCircle(getWidth() - 6 * u, 10 * u, (14 + i * 10.5f) * u, paint);
            }
        }
    }

    private void askServer(String message)
    {
        EditText address = new EditText(this);
        address.setSingleLine();
        address.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        address.setImeOptions(EditorInfo.IME_ACTION_GO);
        address.setHint("192.168.1.14");
        address.setHintTextColor(0xFF6B7B75);
        address.setTextColor(INK);
        address.setTextSize(20);
        address.setPadding(dp(16), dp(14), dp(16), dp(14));
        address.setBackground(box(FIELD, 0xFF33433E));

        if (server() != null)
        {
            address.setText(server().substring(8));
        }

        TextView error = text(message == null ? "" : message, 15, ACCENT);
        error.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        TextView[] go = new TextView[1];
        go[0] = button("Continuer", true, () ->
        {
            String target;

            try
            {
                target = Trust.parseAddress(address.getText().toString());
            }
            catch (IllegalArgumentException e)
            {
                error.setText(e.getMessage());
                return;
            }

            error.setText("");
            go[0].setEnabled(false);
            go[0].setText("Connexion…");
            new Thread(() ->
            {
                String found = null;
                String problem = null;

                try
                {
                    found = Trust.probe(target);
                }
                catch (Exception e)
                {
                    problem = "Serveur injoignable. Vérifiez l'adresse, et que cet appareil est sur le même réseau que "
                              + "le PC serveur.";
                }

                String fp = found;
                String failure = problem;
                runOnUiThread(() ->
                {
                    if (isDestroyed() || !go[0].isAttachedToWindow())
                    {
                        return;
                    }

                    go[0].setEnabled(true);
                    go[0].setText("Continuer");

                    if (failure != null)
                    {
                        error.setText(failure);
                    }
                    else if (fp == null || (target.equals(server()) && fp.equals(pin())))
                    {
                        trust(target, fp);
                    }
                    else
                    {
                        askTrust(target, fp);
                    }
                });
            }).start();
        });

        address.setOnEditorActionListener((v, action, event) ->
        {
            if (go[0].isEnabled())
            {
                go[0].performClick();
            }

            return true;
        });

        show("Vos jeux,\ndans la poche.",
             text("Entrez l'adresse du PC qui héberge RaxoShare. Elle s'affiche sur ce PC : menu Démarrer, « Serveur "
                  + "RaxoShare ».",
                  17, MUTED),
             address, go[0], error);
    }

    private void askTrust(String target, String fp)
    {
        TextView code = text(fp, 16, INK);
        code.setTypeface(Typeface.MONOSPACE);
        code.setPadding(dp(18), dp(16), dp(18), dp(16));
        code.setBackground(box(PANEL, 0));
        show("Vérifiez\nle serveur",
             text("Cette empreinte doit être identique à celle affichée sur le PC serveur. Si elle diffère, ne "
                  + "continuez pas.",
                  17, MUTED),
             code, button("L'empreinte correspond", true, () -> trust(target, fp)),
             button("Retour", false, () -> askServer(null)));
    }

    private void trust(String target, String fp)
    {
        settings.edit().putString("adresse", target).putString("empreinte", fp).apply();
        openApp();
    }

    private void unreachable()
    {
        show("Serveur\ninjoignable",
             text(server() + " ne répond pas. Le PC est peut-être éteint, ou cet appareil est sur un autre réseau.", 17,
                  MUTED),
             button("Réessayer", true, this::openApp), button("Changer de serveur", false, () -> askServer(null)));
    }

    // ---------- interface web ----------
    private boolean isServer(Uri u)
    {
        return "https".equals(u.getScheme()) && Uri.parse(server()).getAuthority().equalsIgnoreCase(u.getAuthority());
    }

    private void openApp()
    {
        closeWeb();
        root.removeAllViews();
        web = new WebView(this);
        web.setBackgroundColor(BG);
        root.addView(web);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setMediaPlaybackRequiresUserGesture(false); // mélodie de démarrage
        s.setUserAgentString(s.getUserAgentString() + " RaxoShareAndroid/" + AppUpdate.version(this));
        CookieManager.getInstance().setAcceptThirdPartyCookies(web, false);
        web.setWebViewClient(new WebViewClient()
        {
            // Seul le certificat dont l'utilisateur a vérifié l'empreinte est accepté.
            @Override
            public void onReceivedSslError(WebView v, SslErrorHandler handler, SslError error)
            {
                X509Certificate cert = error.getCertificate().getX509Certificate();

                if (pin() != null && cert != null && isServer(Uri.parse(error.getUrl()))
                    && Trust.fingerprint(cert).equals(pin()))
                {
                    handler.proceed();
                    return;
                }

                handler.cancel();
                root.post(() -> askServer("Le certificat du serveur a changé. Vérifiez de nouveau son empreinte."));
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r)
            {
                if (isServer(r.getUrl()))
                {
                    return false;
                }

                try
                {
                    startActivity(new Intent(Intent.ACTION_VIEW, r.getUrl()));
                }
                catch (ActivityNotFoundException e)
                {
                    // aucun navigateur
                }

                return true;
            }

            @Override
            public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError e)
            {
                if (r.isForMainFrame() && v == web && e.getErrorCode() != ERROR_FAILED_SSL_HANDSHAKE)
                {
                    root.post(MainActivity.this::unreachable);
                }
            }
        });

        web.setWebChromeClient(new WebChromeClient()
        {
            @Override
            public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> callback, FileChooserParams params)
            {
                if (picking != null)
                {
                    picking.onReceiveValue(null);
                }

                picking = callback;

                try
                {
                    startActivityForResult(params.createIntent(), PICK_FILE);
                }
                catch (ActivityNotFoundException e)
                {
                    picking = null;
                    return false;
                }

                return true;
            }
        });

        web.setDownloadListener((url, agent, disposition, type, length) ->
        {
            if (!isServer(Uri.parse(url)))
            {
                return;
            }

            if (AppUpdate.PATH.equals(Uri.parse(url).getPath()))
            {
                AppUpdate.start(this, url, pin());
                return;
            }

            String name = fileName(url, disposition, type);
            download = new Intent(this, DownloadService.class)
                               .putExtra(DownloadService.URL, url)
                               .putExtra(DownloadService.NAME, name)
                               .putExtra(DownloadService.COOKIE, CookieManager.getInstance().getCookie(url))
                               .putExtra(DownloadService.PIN, pin());
            startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT)
                                           .addCategory(Intent.CATEGORY_OPENABLE)
                                           .setType("application/zip")
                                           .putExtra(Intent.EXTRA_TITLE, name),
                                   SAVE_ZIP);
        });

        web.loadUrl(server() + "/app.html");
    }

    /** Le nom accentué est dans filename*, que URLUtil ignore sur les anciens Android. */
    private static String fileName(String url, String disposition, String type)
    {
        Matcher m = Pattern.compile("filename\\*=UTF-8''([^;]+)", Pattern.CASE_INSENSITIVE)
                            .matcher(disposition == null ? "" : disposition);

        if (m.find())
        {
            try
            {
                return URLDecoder.decode(m.group(1).replace("+", "%2B"), "UTF-8");
            }
            catch (Exception e)
            {
                // nom simple
            }
        }

        return URLUtil.guessFileName(url, disposition, type);
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data)
    {
        super.onActivityResult(request, result, data);

        if (request == PICK_FILE && picking != null)
        {
            picking.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(result, data));
            picking = null;
        }
        else if (request == SAVE_ZIP && download != null)
        {
            if (result == RESULT_OK && data != null && data.getData() != null)
            {
                if (Build.VERSION.SDK_INT >= 33)
                {
                    requestPermissions(new String[] {Manifest.permission.POST_NOTIFICATIONS}, 0);
                }

                // Le droit d'écrire le fichier choisi est transmis au service.
                startForegroundService(download.setData(data.getData())
                                               .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION
                                                         | Intent.FLAG_GRANT_WRITE_URI_PERMISSION));
                Toast.makeText(this, "Téléchargement en cours : suivez-le dans les notifications.", Toast.LENGTH_LONG)
                        .show();
            }

            download = null;
        }
    }
}
