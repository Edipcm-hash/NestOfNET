package com.nestofnet.mobile;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.res.Configuration;
import android.graphics.Color;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.Spannable;
import android.text.SpannableStringBuilder;
import android.text.style.ForegroundColorSpan;
import android.util.TypedValue;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.inputmethod.InputMethodManager;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.Spinner;
import android.widget.Switch;
import android.widget.TextView;

import com.nestofnet.mobile.data.DemoData;
import com.nestofnet.mobile.data.Prefs;
import com.nestofnet.mobile.model.EventItem;
import com.nestofnet.mobile.model.ProfileInfo;
import com.nestofnet.mobile.model.ProfilesInfo;
import com.nestofnet.mobile.model.ScopeConfig;
import com.nestofnet.mobile.model.ScopeProfile;
import com.nestofnet.mobile.model.Snapshot;
import com.nestofnet.mobile.model.TrafficSample;
import com.nestofnet.mobile.net.EngineClient;
import com.nestofnet.mobile.net.EngineException;
import com.nestofnet.mobile.ui.StatusOrbView;
import com.nestofnet.mobile.ui.TrafficGraphView;
import com.nestofnet.mobile.util.Fmt;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Single-screen NestOfNET mobile client. It talks to the Windows control API and mirrors
 * the desktop dashboard, scope, profiles, logs and settings pages.
 */
public final class MainActivity extends Activity {

    public static final String EXTRA_DEMO = "demo";
    public static final String EXTRA_PAGE = "page";
    public static final String EXTRA_HOST = "host";
    public static final String EXTRA_PORT = "port";
    public static final String EXTRA_TOKEN = "token";

    private static final int REFRESH_VALUES[] = { 1, 2, 5, 10 };

    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService io = Executors.newSingleThreadExecutor();

    private Prefs prefs;
    private EngineClient engine;
    private DemoData demoData = new DemoData();
    private boolean demo;
    private boolean paused;
    private boolean busy;
    private boolean offline;
    private boolean fetchInFlight;
    private boolean fetchingScope;
    private boolean fetchingProfiles;
    private int tickCount;
    private int lastEventSeq;
    private String page = "dashboard";
    private String logName = "engine";
    private String lastError = "";
    private Snapshot snapshot;
    private ScopeConfig scope;
    private ProfilesInfo profiles;
    private final List<EventItem> events = new ArrayList<EventItem>();

    private int mint, iris, muted, textColor, text2, amber, red, violet, navBg;

    // header
    private TextView headerSub, statusPill;
    // nav
    private LinearLayout navDashboard, navScope, navProfiles, navLogs, navSettings;
    private ImageView navIconDashboard, navIconScope, navIconProfiles, navIconLogs, navIconSettings;
    private TextView navLabelDashboard, navLabelScope, navLabelProfiles, navLabelLogs, navLabelSettings;
    // pages
    private View pageDashboard, pageScope, pageProfiles, pageLogs, pageSettings;
    private LinearLayout bottomNav;
    // dashboard
    private LinearLayout bannerCard;
    private TextView bannerTitle, bannerDesc;
    private Button bannerAction;
    private StatusOrbView orb;
    private TextView heroState, heroDetail, heroMeta, liveBadge;
    private Button btnPrimary, btnRepair, btnReconnect;
    private ProgressBar busyBar;
    private TextView latencyValue, latencySub, downValue, downSub, upValue, upSub, ipValue, ipSub;
    private TrafficGraphView graph;
    private TextView detailMode, detailEndpoint, detailTun, detailDns, detailUptime, detailProvider, detailToday;
    private TextView scopeEdit;
    private LinearLayout scopeChips;
    private TextView hostService, hostEngine, hostKillSwitch;
    private LinearLayout eventList;
    // scope
    private TextView modeAuto, modeWarp, modeDpi, modeDesc;
    private Switch switchAllApps;
    private LinearLayout scopeList;
    // profiles
    private TextView profileSsid;
    private LinearLayout profileList;
    // logs
    private TextView logTabEngine, logTabTunnel, logTabFrag, logTabGuard, logText, logStatus;
    private EditText logSearch;
    // settings
    private EditText editHost, editPort, editToken;
    private TextView connectionHint, langTr, langEn, settingsVersion, settingsEngine, settingsServer, settingsLicense;
    private Spinner spinnerInterval;
    private Switch switchDemo;
    private TextView toast;
    private View root;
    private LinearLayout shell;

    @Override
    protected void attachBaseContext(Context base) {
        Locale locale = new Locale(Prefs.languageOf(base));
        Locale.setDefault(locale);
        Configuration configuration = new Configuration(base.getResources().getConfiguration());
        configuration.setLocale(locale);
        super.attachBaseContext(base.createConfigurationContext(configuration));
    }

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        prefs = new Prefs(this);
        applyIntentExtras(getIntent());
        demo = prefs.demo();
        setContentView(R.layout.activity_main);
        bindColors();
        bindViews();
        applyInsets();
        bindHeader();
        bindNav();
        bindActions();
        bindSettings();
        bindLogs();
        setupViews();
        page = getIntent().hasExtra(EXTRA_PAGE) ? getIntent().getStringExtra(EXTRA_PAGE) : prefs.lastPage();
        if (page == null || page.length() == 0) page = "dashboard";
        showPage(page);
        if (demo) {
            applySnapshot(Snapshot.from(demoData.status()));
            applyTraffic(demoData.traffic());
            applyEvents(demoData.events(0));
        } else if (!prefs.configured()) {
            applyNoServer();
        }
        fetchNow();
    }

    @Override
    protected void onResume() {
        super.onResume();
        paused = false;
        orb.startAnimation();
        fetchNow();
    }

    @Override
    protected void onPause() {
        paused = true;
        main.removeCallbacks(tick);
        orb.stopAnimation();
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        main.removeCallbacksAndMessages(null);
        io.shutdownNow();
        super.onDestroy();
    }

    // ------------------------------------------------------------------ setup --

    private void applyIntentExtras(Intent intent) {
        if (intent == null) return;
        if (intent.hasExtra(EXTRA_HOST)) {
            String host = intent.getStringExtra(EXTRA_HOST);
            int port = intent.hasExtra(EXTRA_PORT) ? intent.getIntExtra(EXTRA_PORT, 9098) : prefs.port();
            String token = intent.hasExtra(EXTRA_TOKEN) ? intent.getStringExtra(EXTRA_TOKEN) : prefs.token();
            prefs.saveConnection(host, port, token);
        }
        if (intent.hasExtra(EXTRA_DEMO)) prefs.setDemo(intent.getBooleanExtra(EXTRA_DEMO, false));
        if (intent.hasExtra(EXTRA_PAGE)) prefs.setLastPage(intent.getStringExtra(EXTRA_PAGE));
    }

    private void bindColors() {
        mint = getColor(R.color.mint);
        iris = getColor(R.color.iris);
        muted = getColor(R.color.muted);
        textColor = getColor(R.color.text);
        text2 = getColor(R.color.text2);
        amber = getColor(R.color.amber);
        red = getColor(R.color.red);
        violet = getColor(R.color.violet);
        navBg = getColor(R.color.nav_bg);
    }

    private void bindViews() {
        root = findViewById(R.id.root);
        shell = (LinearLayout) findViewById(R.id.shell);
        headerSub = (TextView) findViewById(R.id.headerSub);
        statusPill = (TextView) findViewById(R.id.statusPill);
        bottomNav = (LinearLayout) findViewById(R.id.bottomNav);

        navDashboard = (LinearLayout) findViewById(R.id.nav_dashboard);
        navScope = (LinearLayout) findViewById(R.id.nav_scope);
        navProfiles = (LinearLayout) findViewById(R.id.nav_profiles);
        navLogs = (LinearLayout) findViewById(R.id.nav_logs);
        navSettings = (LinearLayout) findViewById(R.id.nav_settings);
        navIconDashboard = (ImageView) findViewById(R.id.navIconDashboard);
        navIconScope = (ImageView) findViewById(R.id.navIconScope);
        navIconProfiles = (ImageView) findViewById(R.id.navIconProfiles);
        navIconLogs = (ImageView) findViewById(R.id.navIconLogs);
        navIconSettings = (ImageView) findViewById(R.id.navIconSettings);
        navLabelDashboard = (TextView) findViewById(R.id.navLabelDashboard);
        navLabelScope = (TextView) findViewById(R.id.navLabelScope);
        navLabelProfiles = (TextView) findViewById(R.id.navLabelProfiles);
        navLabelLogs = (TextView) findViewById(R.id.navLabelLogs);
        navLabelSettings = (TextView) findViewById(R.id.navLabelSettings);

        pageDashboard = findViewById(R.id.page_dashboard);
        pageScope = findViewById(R.id.page_scope);
        pageProfiles = findViewById(R.id.page_profiles);
        pageLogs = findViewById(R.id.page_logs);
        pageSettings = findViewById(R.id.page_settings);

        bannerCard = (LinearLayout) findViewById(R.id.bannerCard);
        bannerTitle = (TextView) findViewById(R.id.bannerTitle);
        bannerDesc = (TextView) findViewById(R.id.bannerDesc);
        bannerAction = (Button) findViewById(R.id.bannerAction);
        orb = (StatusOrbView) findViewById(R.id.orb);
        heroState = (TextView) findViewById(R.id.heroState);
        heroDetail = (TextView) findViewById(R.id.heroDetail);
        heroMeta = (TextView) findViewById(R.id.heroMeta);
        btnPrimary = (Button) findViewById(R.id.btnPrimary);
        btnRepair = (Button) findViewById(R.id.btnRepair);
        btnReconnect = (Button) findViewById(R.id.btnReconnect);
        busyBar = (ProgressBar) findViewById(R.id.busyBar);
        latencyValue = (TextView) findViewById(R.id.latencyValue);
        latencySub = (TextView) findViewById(R.id.latencySub);
        downValue = (TextView) findViewById(R.id.downValue);
        downSub = (TextView) findViewById(R.id.downSub);
        upValue = (TextView) findViewById(R.id.upValue);
        upSub = (TextView) findViewById(R.id.upSub);
        ipValue = (TextView) findViewById(R.id.ipValue);
        ipSub = (TextView) findViewById(R.id.ipSub);
        graph = (TrafficGraphView) findViewById(R.id.graph);
        liveBadge = (TextView) findViewById(R.id.liveBadge);
        detailMode = (TextView) findViewById(R.id.detailMode);
        detailEndpoint = (TextView) findViewById(R.id.detailEndpoint);
        detailTun = (TextView) findViewById(R.id.detailTun);
        detailDns = (TextView) findViewById(R.id.detailDns);
        detailUptime = (TextView) findViewById(R.id.detailUptime);
        detailProvider = (TextView) findViewById(R.id.detailProvider);
        detailToday = (TextView) findViewById(R.id.detailToday);
        scopeEdit = (TextView) findViewById(R.id.scopeEdit);
        scopeChips = (LinearLayout) findViewById(R.id.scopeChips);
        hostService = (TextView) findViewById(R.id.hostService);
        hostEngine = (TextView) findViewById(R.id.hostEngine);
        hostKillSwitch = (TextView) findViewById(R.id.hostKillSwitch);
        eventList = (LinearLayout) findViewById(R.id.eventList);

        modeAuto = (TextView) findViewById(R.id.modeAuto);
        modeWarp = (TextView) findViewById(R.id.modeWarp);
        modeDpi = (TextView) findViewById(R.id.modeDpi);
        modeDesc = (TextView) findViewById(R.id.modeDesc);
        switchAllApps = (Switch) findViewById(R.id.switchAllApps);
        scopeList = (LinearLayout) findViewById(R.id.scopeList);

        profileSsid = (TextView) findViewById(R.id.profileSsid);
        profileList = (LinearLayout) findViewById(R.id.profileList);

        logTabEngine = (TextView) findViewById(R.id.logTabEngine);
        logTabTunnel = (TextView) findViewById(R.id.logTabTunnel);
        logTabFrag = (TextView) findViewById(R.id.logTabFrag);
        logTabGuard = (TextView) findViewById(R.id.logTabGuard);
        logText = (TextView) findViewById(R.id.logText);
        logStatus = (TextView) findViewById(R.id.logStatus);
        logSearch = (EditText) findViewById(R.id.logSearch);

        editHost = (EditText) findViewById(R.id.editHost);
        editPort = (EditText) findViewById(R.id.editPort);
        editToken = (EditText) findViewById(R.id.editToken);
        connectionHint = (TextView) findViewById(R.id.connectionHint);
        langTr = (TextView) findViewById(R.id.langTr);
        langEn = (TextView) findViewById(R.id.langEn);
        settingsVersion = (TextView) findViewById(R.id.settingsVersion);
        settingsEngine = (TextView) findViewById(R.id.settingsEngine);
        settingsServer = (TextView) findViewById(R.id.settingsServer);
        settingsLicense = (TextView) findViewById(R.id.settingsLicense);
        spinnerInterval = (Spinner) findViewById(R.id.spinnerInterval);
        switchDemo = (Switch) findViewById(R.id.switchDemo);
        toast = (TextView) findViewById(R.id.toast);
    }

    private void applyInsets() {
        root.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            @Override
            public WindowInsets onApplyWindowInsets(View view, WindowInsets insets) {
                int top = 0;
                int bottom = 0;
                if (Build.VERSION.SDK_INT >= 30) {
                    android.graphics.Insets bars = insets.getInsets(WindowInsets.Type.systemBars());
                    top = bars.top;
                    bottom = bars.bottom;
                } else {
                    top = insets.getSystemWindowInsetTop();
                    bottom = insets.getSystemWindowInsetBottom();
                }
                shell.setPadding(0, top, 0, 0);
                ViewGroup.LayoutParams params = bottomNav.getLayoutParams();
                if (params != null) {
                    params.height = dp(64) + bottom;
                    bottomNav.setLayoutParams(params);
                    bottomNav.setPadding(0, 0, 0, bottom);
                }
                View toastView = toast;
                ViewGroup.MarginLayoutParams toastParams = (ViewGroup.MarginLayoutParams) toastView.getLayoutParams();
                if (toastParams != null) {
                    toastParams.bottomMargin = dp(80) + bottom;
                    toastView.setLayoutParams(toastParams);
                }
                return insets;
            }
        });
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController controller = getWindow().getInsetsController();
            if (controller != null) {
                controller.setSystemBarsAppearance(0, WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS);
            }
        }
        root.requestApplyInsets();
    }

    private void bindHeader() {
        String version = BuildConfig.VERSION_NAME;
        headerSub.setText(getString(R.string.app_subtitle) + " · v" + version + (demo ? " · DEMO" : ""));
        settingsVersion.setText(version + " (" + BuildConfig.VERSION_CODE + ")");
        settingsEngine.setText(R.string.settings_unknown);
        settingsLicense.setText("MIT");
        connectionHint.setText(getString(R.string.settings_hint_usb) + "\n\n" + getString(R.string.settings_hint_lan));
        findViewById(R.id.refreshButton).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                toast(getString(R.string.refresh));
                fetchNow();
            }
        });
    }

    private void bindNav() {
        navDashboard.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("dashboard"); }
        });
        navScope.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("scope"); }
        });
        navProfiles.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("profiles"); }
        });
        navLogs.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("logs"); }
        });
        navSettings.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("settings"); }
        });
        scopeEdit.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("scope"); }
        });
    }

    private void bindActions() {
        btnPrimary.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { primaryAction(); }
        });
        btnRepair.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { runCommand("repair", null, 0, null); }
        });
        btnReconnect.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { runCommand("reconnect", null, R.string.toast_connected, null); }
        });
        bannerAction.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("settings"); }
        });
        modeAuto.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectMode("auto"); }
        });
        modeWarp.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectMode("warp"); }
        });
        modeDpi.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectMode("dpi"); }
        });
        switchAllApps.setOnCheckedChangeListener(new android.widget.CompoundButton.OnCheckedChangeListener() {
            @Override
            public void onCheckedChanged(android.widget.CompoundButton buttonView, boolean isChecked) {
                if (scope == null || scope.allApps() == isChecked) return;
                scope.setAllApps(isChecked);
                pushScope();
            }
        });
        findViewById(R.id.btnSaveProfile).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { askProfileName(); }
        });
    }

    private void bindSettings() {
        editHost.setText(prefs.host());
        editPort.setText(String.valueOf(prefs.port()));
        editToken.setText(prefs.token());
        updateSettingsServer();

        ArrayAdapter<String> adapter = new ArrayAdapter<String>(this,
                android.R.layout.simple_spinner_item, getResources().getStringArray(R.array.refresh_intervals));
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        spinnerInterval.setAdapter(adapter);
        spinnerInterval.setSelection(intervalIndex(prefs.intervalSeconds()));
        spinnerInterval.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override
            public void onItemSelected(AdapterView<?> parent, View view, int position, long id) {
                int seconds = REFRESH_VALUES[Math.min(REFRESH_VALUES.length - 1, position)];
                if (seconds == prefs.intervalSeconds()) return;
                prefs.setIntervalSeconds(seconds);
                fetchNow();
            }

            @Override
            public void onNothingSelected(AdapterView<?> parent) {
            }
        });

        langTr.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { changeLanguage("tr"); }
        });
        langEn.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { changeLanguage("en"); }
        });
        switchDemo.setOnCheckedChangeListener(new android.widget.CompoundButton.OnCheckedChangeListener() {
            @Override
            public void onCheckedChanged(android.widget.CompoundButton buttonView, boolean isChecked) {
                if (isChecked == demo) return;
                setDemo(isChecked);
            }
        });
        findViewById(R.id.btnSaveConnection).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { saveConnection(); }
        });
        findViewById(R.id.btnTest).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { testConnection(); }
        });
    }

    private void bindLogs() {
        logTabEngine.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectLogTab("engine"); }
        });
        logTabTunnel.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectLogTab("tunnel"); }
        });
        logTabFrag.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectLogTab("frag"); }
        });
        logTabGuard.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { selectLogTab("guard"); }
        });
        findViewById(R.id.btnCopyLogs).setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { copyLogs(); }
        });
        logSearch.addTextChangedListener(new android.text.TextWatcher() {
            @Override
            public void beforeTextChanged(CharSequence s, int start, int count, int after) {
            }

            @Override
            public void onTextChanged(CharSequence s, int start, int before, int count) {
                renderLogs();
            }

            @Override
            public void afterTextChanged(android.text.Editable s) {
            }
        });
    }

    private void setupViews() {
        applySegment(langTr, "tr".equals(Prefs.languageOf(this)));
        applySegment(langEn, "en".equals(Prefs.languageOf(this)));
        switchDemo.setChecked(demo);
        applySegment(modeAuto, false);
        applySegment(modeWarp, false);
        applySegment(modeDpi, false);
        selectLogTab("engine");
        syncSettingsState();
    }

    private void syncSettingsState() {
        settingsServer.setText(prefs.configured() ? prefs.host() + ":" + prefs.port() : "—");
        switchDemo.setChecked(demo);
    }

    // ---------------------------------------------------------------- navigation --

    private void showPage(String key) {
        if (key == null || key.length() == 0) key = "dashboard";
        page = key;
        pageDashboard.setVisibility("dashboard".equals(key) ? View.VISIBLE : View.GONE);
        pageScope.setVisibility("scope".equals(key) ? View.VISIBLE : View.GONE);
        pageProfiles.setVisibility("profiles".equals(key) ? View.VISIBLE : View.GONE);
        pageLogs.setVisibility("logs".equals(key) ? View.VISIBLE : View.GONE);
        pageSettings.setVisibility("settings".equals(key) ? View.VISIBLE : View.GONE);
        selectNav(navDashboard, navIconDashboard, navLabelDashboard, "dashboard".equals(key));
        selectNav(navScope, navIconScope, navLabelScope, "scope".equals(key));
        selectNav(navProfiles, navIconProfiles, navLabelProfiles, "profiles".equals(key));
        selectNav(navLogs, navIconLogs, navLabelLogs, "logs".equals(key));
        selectNav(navSettings, navIconSettings, navLabelSettings, "settings".equals(key));
        prefs.setLastPage(key);
        if ("scope".equals(key)) fetchScope();
        if ("profiles".equals(key)) fetchProfiles();
        if ("logs".equals(key)) loadLogsNow();
        if ("settings".equals(key)) syncSettingsState();
    }

    private void selectNav(LinearLayout item, ImageView icon, TextView label, boolean active) {
        int color = active ? mint : muted;
        icon.setColorFilter(color);
        label.setTextColor(color);
    }

    // ------------------------------------------------------------------- polling --

    private final Runnable tick = new Runnable() {
        @Override
        public void run() {
            if (paused) return;
            if (busy || fetchInFlight) {
                schedule();
                return;
            }
            if (!demo && !prefs.configured()) {
                applyNoServer();
                schedule();
                return;
            }
            fetchInFlight = true;
            final int tickNo = ++tickCount;
            io.execute(new Runnable() {
                @Override
                public void run() {
                    try {
                        final JSONObject statusJson = demo ? demoData.status() : client().status();
                        final JSONObject trafficJson = (tickNo % 2 == 1)
                                ? (demo ? demoData.traffic() : client().traffic()) : null;
                        final JSONObject eventsJson = (tickNo % 2 == 1)
                                ? (demo ? demoData.events(lastEventSeq) : client().events(lastEventSeq)) : null;
                        final JSONObject profilesJson = "profiles".equals(page)
                                ? (demo ? demoData.profiles() : client().profiles()) : null;
                        final JSONObject logsJson = "logs".equals(page)
                                ? (demo ? demoData.logs(logName, 400) : client().logs(logName, 400)) : null;
                        main.post(new Runnable() {
                            @Override
                            public void run() {
                                fetchInFlight = false;
                                offline = false;
                                lastError = "";
                                applySnapshot(Snapshot.from(statusJson));
                                if (trafficJson != null) applyTraffic(trafficJson);
                                if (eventsJson != null) applyEvents(eventsJson);
                                if (profilesJson != null) renderProfiles(ProfilesInfo.from(profilesJson));
                                if (logsJson != null) renderLogs(logsJson);
                                schedule();
                            }
                        });
                    } catch (final Exception ex) {
                        main.post(new Runnable() {
                            @Override
                            public void run() {
                                fetchInFlight = false;
                                offline = true;
                                lastError = errorText(ex);
                                applyOffline();
                                schedule();
                            }
                        });
                    }
                }
            });
        }
    };

    private void schedule() {
        main.removeCallbacks(tick);
        if (paused) return;
        int interval = prefs.intervalSeconds() * 1000;
        main.postDelayed(tick, interval);
    }

    private void fetchNow() {
        main.removeCallbacks(tick);
        main.post(tick);
    }

    private EngineClient client() {
        if (engine == null) engine = new EngineClient(prefs.host(), prefs.port(), prefs.token());
        return engine;
    }

    // ------------------------------------------------------------------ rendering --

    private void applySnapshot(Snapshot next) {
        snapshot = next;
        String state = offline ? "offline" : next.effectiveState();
        int color = stateColor(state);
        heroState.setTextColor(color);
        heroState.setText(stateLabel(state));
        if (!offline) {
            orb.setState(next.effectiveState());
            orb.setBusy(busy || "connecting".equals(next.effectiveState()));
            statusPill.setText(stateLabel(next.effectiveState()));
            statusPill.setTextColor(color);
            statusPill.setBackgroundResource(R.drawable.bg_pill);
        }
        headerSub.setText(getString(R.string.app_subtitle) + " · v" + BuildConfig.VERSION_NAME + (demo ? " · DEMO" : ""));

        String detail;
        String effective = next.effectiveState();
        if ("connected".equals(effective)) {
            detail = getString(R.string.tunnel_healthy) + " · " +
                    ("warp".equals(next.mode) ? "WARP" : "DPI") + " · " +
                    ("warp".equals(next.mode) ? getString(R.string.ip_hidden) : getString(R.string.ip_visible));
        } else if ("degraded".equals(effective)) {
            detail = next.lastError != null && next.lastError.length() > 0
                    ? Fmt.clip(next.lastError, 120)
                    : getString(R.string.tunnel_problem) + " · " + getString(R.string.btn_repair);
        } else if ("connecting".equals(effective)) {
            detail = getString(R.string.state_connecting) + "…";
        } else if ("not_installed".equals(effective)) {
            detail = getString(R.string.tunnel_closed) + " · " + getString(R.string.btn_connect);
        } else {
            detail = getString(R.string.tunnel_closed);
        }
        heroDetail.setText(detail);
        int enabledCustom = 0;
        for (ScopeProfile profile : next.profiles) {
            if (profile.enabled && "custom".equals(profile.kind)) enabledCustom++;
        }
        String browser = next.browserName.length() > 0 ? next.browserName : getString(R.string.hero_browser_fallback);
        heroMeta.setText(next.allApps
                ? getString(R.string.scope_all_title)
                : "Discord · " + browser + " · " + (enabledCustom > 0
                        ? getString(R.string.hero_extra, enabledCustom)
                        : getString(R.string.hero_custom_none)));

        latencyValue.setText(Fmt.ms(next.latencyMs));
        latencySub.setText(next.latencyMs > 0
                ? ("warp".equals(next.mode) ? getString(R.string.over_warp) : getString(R.string.over_dpi))
                : getString(R.string.not_measured));
        downValue.setText(Fmt.rate(next.rxBps));
        downSub.setText(getString(R.string.session) + " " + Fmt.bytes(next.rx));
        upValue.setText(Fmt.rate(next.txBps));
        upSub.setText(getString(R.string.session) + " " + Fmt.bytes(next.tx));
        ipValue.setText(next.publicIp.length() > 0 ? next.publicIp : "—");
        ipSub.setText("warp".equals(next.mode) && next.connected()
                ? "Cloudflare WARP · " + getString(R.string.ip_hidden)
                : (next.connected() ? "DPI · " + getString(R.string.ip_visible) : "—"));

        detailMode.setText(next.modeLabel + (next.autoMode ? getString(R.string.auto_suffix) : ""));
        detailEndpoint.setText(next.endpointAddress.length() > 0
                ? next.endpointAddress + ":" + next.endpointPort : "—");
        detailTun.setText(next.tunPresent ? "Up" : "Down");
        detailDns.setText(next.dnsOk ? "DoH" + (next.dnsMs > 0 ? " · " + next.dnsMs + " ms" : "") : "—");
        detailUptime.setText(Fmt.duration(next.uptime));
        detailProvider.setText(Fmt.provider(next.providerName, next.providerAsn, next.providerOrg, next.providerCountry));
        detailToday.setText("↓ " + Fmt.bytes(next.todayRx) + " · ↑ " + Fmt.bytes(next.todayTx));

        hostService.setText(next.serviceInstalled
                ? (next.serviceRunning ? getString(R.string.host_running) : getString(R.string.host_stopped))
                : getString(R.string.host_not_installed));
        hostEngine.setText(next.hostRunning
                ? "NestCore · " + Fmt.duration(next.uptime) : getString(R.string.host_stopped));
        hostKillSwitch.setText(next.leakArmed
                ? getString(R.string.host_armed, next.leakRules) : getString(R.string.host_disarmed));

        settingsEngine.setText(next.engineVersion.length() > 0 ? next.engineVersion : getString(R.string.settings_unknown));
        updateSettingsServer();

        if (busy) btnPrimary.setText(R.string.btn_working);
        else if (next.running) btnPrimary.setText(R.string.btn_disconnect);
        else btnPrimary.setText(R.string.btn_connect);
        btnPrimary.setEnabled(!busy && (demo || prefs.configured()));
        btnRepair.setEnabled(!busy && (demo || prefs.configured()));
        btnReconnect.setEnabled(!busy && (demo || prefs.configured()));

        renderScopeChips(next);
        updateBanner();
    }

    private void renderScopeChips(Snapshot next) {
        scopeChips.removeAllViews();
        int custom = 0;
        for (ScopeProfile profile : next.profiles) {
            if (!profile.enabled) continue;
            if ("custom".equals(profile.kind)) {
                custom++;
                continue;
            }
            String name = "browser".equals(profile.id) && next.browserName.length() > 0
                    ? next.browserName : profile.name;
            scopeChips.addView(chip(name + " · " + getString(R.string.scope_process_chip, profile.processCount)));
        }
        if (custom > 0) scopeChips.addView(chip(getString(R.string.scope_custom_chip, custom)));
        if (next.allApps) scopeChips.addView(chip(getString(R.string.scope_all_title)));
        if (scopeChips.getChildCount() == 0) scopeChips.addView(chip(getString(R.string.scope_empty)));
    }

    private TextView chip(String label) {
        TextView view = new TextView(this);
        view.setText(label);
        view.setTextColor(text2);
        view.setTextSize(TypedValue.COMPLEX_UNIT_SP, 10.5f);
        view.setBackgroundResource(R.drawable.bg_chip);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        params.rightMargin = dp(6);
        view.setLayoutParams(params);
        view.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showPage("scope"); }
        });
        return view;
    }

    private void applyTraffic(JSONObject json) {
        List<TrafficSample> samples = TrafficSample.list(json);
        List<Long> down = new ArrayList<Long>();
        List<Long> up = new ArrayList<Long>();
        for (TrafficSample sample : samples) {
            down.add(sample.down);
            up.add(sample.up);
        }
        graph.setData(down, up);
        liveBadge.setText(demo ? "DEMO" : getString(R.string.last_60s));
    }

    private void applyEvents(JSONObject json) {
        List<EventItem> items = EventItem.list(json);
        for (EventItem item : items) {
            if (item.seq <= lastEventSeq) continue;
            lastEventSeq = Math.max(lastEventSeq, item.seq);
            events.add(item);
        }
        while (events.size() > 30) events.remove(0);
        renderEvents();
    }

    private void renderEvents() {
        eventList.removeAllViews();
        int start = Math.max(0, events.size() - 5);
        for (int i = events.size() - 1; i >= start; i--) {
            EventItem item = events.get(i);
            LinearLayout row = new LinearLayout(this);
            row.setOrientation(LinearLayout.HORIZONTAL);
            row.setPadding(0, dp(4), 0, dp(4));
            TextView time = new TextView(this);
            time.setText(item.time);
            time.setTextColor(muted);
            time.setTextSize(TypedValue.COMPLEX_UNIT_SP, 9.5f);
            time.setWidth(dp(46));
            TextView text = new TextView(this);
            text.setText(item.text);
            text.setTextColor(eventColor(item.kind));
            text.setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f);
            row.addView(time);
            row.addView(text, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
            eventList.addView(row);
        }
        if (eventList.getChildCount() == 0) {
            TextView empty = new TextView(this);
            empty.setText(getString(R.string.log_empty));
            empty.setTextColor(muted);
            empty.setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f);
            eventList.addView(empty);
        }
    }

    private int eventColor(String kind) {
        if ("error".equals(kind)) return red;
        if ("heal".equals(kind)) return mint;
        if ("mode".equals(kind)) return violet;
        if ("profile".equals(kind) || "scope".equals(kind)) return iris;
        if ("connect".equals(kind)) return mint;
        return text2;
    }

    private void applyOffline() {
        orb.setState("disabled");
        statusPill.setText(R.string.state_offline);
        statusPill.setTextColor(red);
        heroState.setTextColor(red);
        heroState.setText(R.string.state_offline);
        heroDetail.setText(lastError != null && lastError.length() > 0 ? lastError : getString(R.string.error_connect));
        btnPrimary.setEnabled(false);
        btnRepair.setEnabled(false);
        btnReconnect.setEnabled(false);
        updateBanner();
    }

    private void applyNoServer() {
        offline = true;
        lastError = "";
        applyOffline();
        bannerCard.setVisibility(View.VISIBLE);
        bannerTitle.setText(R.string.banner_no_server_title);
        bannerDesc.setText(R.string.banner_no_server_desc);
        bannerAction.setVisibility(View.VISIBLE);
        statusPill.setText(R.string.state_offline);
        settingsServer.setText("—");
    }

    private void updateBanner() {
        if (demo) {
            bannerCard.setVisibility(View.GONE);
            return;
        }
        if (!prefs.configured()) {
            bannerCard.setVisibility(View.VISIBLE);
            bannerTitle.setText(R.string.banner_no_server_title);
            bannerDesc.setText(R.string.banner_no_server_desc);
            bannerAction.setVisibility(View.VISIBLE);
            return;
        }
        if (offline) {
            bannerCard.setVisibility(View.VISIBLE);
            bannerTitle.setText(R.string.banner_error_title);
            bannerDesc.setText(getString(R.string.banner_error_desc,
                    lastError.length() > 0 ? lastError : getString(R.string.error_connect)));
            bannerAction.setVisibility(View.VISIBLE);
            return;
        }
        bannerCard.setVisibility(View.GONE);
    }

    private void updateSettingsServer() {
        settingsServer.setText(prefs.configured()
                ? EngineClient.buildUrl(prefs.host(), prefs.port(), "") : "—");
    }

    // -------------------------------------------------------------------- commands --

    private void primaryAction() {
        if (busy) return;
        if (!demo && !prefs.configured()) {
            toast(R.string.toast_offline);
            showPage("settings");
            return;
        }
        if (snapshot != null && snapshot.running) {
            runCommand("disconnect", null, R.string.toast_disconnected, null);
        } else {
            JSONObject extra = new JSONObject();
            try {
                String mode = scope != null ? scope.mode()
                        : (snapshot != null ? (snapshot.autoMode ? "auto" : snapshot.mode) : "auto");
                extra.put("mode", mode);
            } catch (Exception ignored) {
            }
            runCommand("connect", extra, R.string.toast_connected, null);
        }
    }

    private void runCommand(final String action, final JSONObject extra,
                            final int successMessage, final Runnable after) {
        if (busy) return;
        if (!demo && !prefs.configured()) {
            toast(R.string.toast_offline);
            return;
        }
        setBusy(true);
        io.execute(new Runnable() {
            @Override
            public void run() {
                try {
                    JSONObject result = demo ? demoData.command(action, extra) : client().command(action, extra);
                    final boolean ok = result == null || result.optBoolean("ok", true);
                    final String message = result == null ? "" : result.optString("message", "");
                    main.post(new Runnable() {
                        @Override
                        public void run() {
                            setBusy(false);
                            if (ok) {
                                if (successMessage != 0) toast(successMessage);
                                if (after != null) after.run();
                                fetchNow();
                            } else {
                                toast(message.length() > 0 ? message : getString(R.string.toast_command_failed));
                                fetchNow();
                            }
                        }
                    });
                } catch (final Exception ex) {
                    main.post(new Runnable() {
                        @Override
                        public void run() {
                            setBusy(false);
                            toastError(ex);
                            fetchNow();
                        }
                    });
                }
            }
        });
    }

    private void setBusy(boolean value) {
        busy = value;
        busyBar.setVisibility(value ? View.VISIBLE : View.GONE);
        orb.setBusy(value);
        btnPrimary.setEnabled(!value && (demo || prefs.configured()));
        btnRepair.setEnabled(!value && (demo || prefs.configured()));
        btnReconnect.setEnabled(!value && (demo || prefs.configured()));
        if (value) btnPrimary.setText(R.string.btn_working);
        else if (snapshot != null) {
            if (snapshot.running) btnPrimary.setText(R.string.btn_disconnect);
            else btnPrimary.setText(R.string.btn_connect);
        }
    }

    // ----------------------------------------------------------------------- scope --

    private void fetchScope() {
        if (fetchingScope) return;
        if (!demo && !prefs.configured()) return;
        fetchingScope = true;
        io.execute(new Runnable() {
            @Override
            public void run() {
                try {
                    final JSONObject json = demo ? demoData.scope() : client().scope();
                    main.post(new Runnable() {
                        @Override
                        public void run() {
                            fetchingScope = false;
                            scope = ScopeConfig.from(json);
                            renderScope();
                        }
                    });
                } catch (final Exception ex) {
                    main.post(new Runnable() {
                        @Override
                        public void run() {
                            fetchingScope = false;
                            toastError(ex);
                        }
                    });
                }
            }
        });
    }

    private void renderScope() {
        if (scope == null) {
            switchAllApps.setEnabled(false);
            scopeList.removeAllViews();
            return;
        }
        switchAllApps.setEnabled(true);
        switchAllApps.setChecked(scope.allApps());
        String mode = scope.mode();
        applySegment(modeAuto, "auto".equals(mode));
        applySegment(modeWarp, "warp".equals(mode));
        applySegment(modeDpi, "dpi".equals(mode));
        if ("warp".equals(mode)) modeDesc.setText(R.string.mode_desc_warp);
        else if ("dpi".equals(mode)) modeDesc.setText(R.string.mode_desc_dpi);
        else modeDesc.setText(R.string.mode_desc_auto);
        renderScopeList();
    }

    private void renderScopeList() {
        scopeList.removeAllViews();
        if (scope == null) return;
        for (final ScopeProfile profile : scope.profiles()) {
            View item = getLayoutInflater().inflate(R.layout.item_scope, scopeList, false);
            TextView name = (TextView) item.findViewById(R.id.scopeName);
            TextView summary = (TextView) item.findViewById(R.id.scopeSummary);
            Switch toggle = (Switch) item.findViewById(R.id.scopeSwitch);
            String label = "browser".equals(profile.id) && snapshot != null && snapshot.browserName.length() > 0
                    ? snapshot.browserName : profile.name;
            name.setText(label);
            StringBuilder summaryText = new StringBuilder(getString(R.string.scope_processes, profile.processCount));
            if (profile.domainCount > 0) {
                summaryText.append(" · ").append(getString(R.string.scope_domains, profile.domainCount));
            }
            summary.setText(summaryText);
            toggle.setChecked(profile.enabled);
            toggle.setTag(profile.id);
            toggle.setOnCheckedChangeListener(new android.widget.CompoundButton.OnCheckedChangeListener() {
                @Override
                public void onCheckedChanged(android.widget.CompoundButton buttonView, boolean isChecked) {
                    if (scope == null) return;
                    ScopeProfile current = scope.find((String) buttonView.getTag());
                    if (current == null || current.enabled == isChecked) return;
                    scope.setEnabled((String) buttonView.getTag(), isChecked);
                    pushScope();
                }
            });
            scopeList.addView(item);
        }
    }

    private void pushScope() {
        if (scope == null) return;
        JSONObject extra = new JSONObject();
        try {
            extra.put("scope", new JSONObject(scope.toJson()));
        } catch (Exception ex) {
            toastError(ex);
            return;
        }
        runCommand("set-scope", extra, R.string.toast_scope_updated, new Runnable() {
            @Override
            public void run() { fetchScope(); }
        });
    }

    private void selectMode(String mode) {
        if (snapshot == null) return;
        String current = scope != null ? scope.mode()
                : (snapshot.autoMode ? "auto" : snapshot.mode);
        if (mode.equals(current)) return;
        if (scope != null) scope.setMode(mode);
        applySegment(modeAuto, "auto".equals(mode));
        applySegment(modeWarp, "warp".equals(mode));
        applySegment(modeDpi, "dpi".equals(mode));
        if ("warp".equals(mode)) modeDesc.setText(R.string.mode_desc_warp);
        else if ("dpi".equals(mode)) modeDesc.setText(R.string.mode_desc_dpi);
        else modeDesc.setText(R.string.mode_desc_auto);
        JSONObject extra = new JSONObject();
        try {
            extra.put("mode", mode);
        } catch (Exception ignored) {
        }
        runCommand("set-mode", extra, 0, new Runnable() {
            @Override
            public void run() { fetchScope(); }
        });
    }

    private void applySegment(TextView view, boolean selected) {
        view.setSelected(selected);
        view.setTextColor(selected ? textColor : text2);
    }

    // -------------------------------------------------------------------- profiles --

    private void fetchProfiles() {
        if (fetchingProfiles) return;
        if (!demo && !prefs.configured()) return;
        fetchingProfiles = true;
        io.execute(new Runnable() {
            @Override
            public void run() {
                try {
                    final JSONObject json = demo ? demoData.profiles() : client().profiles();
                    main.post(new Runnable() {
                        @Override
                        public void run() {
                            fetchingProfiles = false;
                            renderProfiles(ProfilesInfo.from(json));
                        }
                    });
                } catch (final Exception ex) {
                    main.post(new Runnable() {
                        @Override
                        public void run() {
                            fetchingProfiles = false;
                            toastError(ex);
                        }
                    });
                }
            }
        });
    }

    private void renderProfiles(ProfilesInfo info) {
        profiles = info;
        profileSsid.setText(info.ssid.length() > 0 ? info.ssid : getString(R.string.settings_unknown));
        profileList.removeAllViews();
        if (info.profiles.isEmpty()) {
            TextView empty = new TextView(this);
            empty.setText(R.string.profiles_empty);
            empty.setTextColor(muted);
            empty.setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f);
            profileList.addView(empty);
            return;
        }
        for (final ProfileInfo profile : info.profiles) {
            View item = getLayoutInflater().inflate(R.layout.item_profile, profileList, false);
            TextView name = (TextView) item.findViewById(R.id.profileName);
            TextView meta = (TextView) item.findViewById(R.id.profileMeta);
            TextView ssids = (TextView) item.findViewById(R.id.profileSsids);
            TextView badge = (TextView) item.findViewById(R.id.profileBadge);
            name.setText(profile.name);
            meta.setText(profile.summary);
            StringBuilder extra = new StringBuilder();
            if (profile.ssids.length() > 0) extra.append(getString(R.string.profiles_auto, profile.ssids));
            if (profile.start.length() > 0 && profile.end.length() > 0) {
                if (extra.length() > 0) extra.append(" · ");
                extra.append(getString(R.string.profiles_window, profile.start, profile.end));
            }
            ssids.setText(extra.toString());
            ssids.setVisibility(extra.length() > 0 ? View.VISIBLE : View.GONE);
            badge.setVisibility(profile.active ? View.VISIBLE : View.GONE);
            item.setOnClickListener(new View.OnClickListener() {
                @Override
                public void onClick(View v) {
                    if (profile.active) return;
                    JSONObject extra = new JSONObject();
                    try {
                        extra.put("id", profile.id);
                    } catch (Exception ignored) {
                    }
                    runCommand("set-profile", extra, R.string.toast_profile_switched, new Runnable() {
                        @Override
                        public void run() { fetchProfiles(); }
                    });
                }
            });
            item.setOnLongClickListener(new View.OnLongClickListener() {
                @Override
                public boolean onLongClick(View v) {
                    confirmDelete(profile);
                    return true;
                }
            });
            profileList.addView(item);
        }
    }

    private void askProfileName() {
        if (!demo && !prefs.configured()) {
            toast(R.string.toast_offline);
            return;
        }
        final EditText input = new EditText(this);
        input.setHint(R.string.profiles_dialog_hint);
        input.setTextColor(textColor);
        input.setHintTextColor(muted);
        int pad = dp(16);
        input.setPadding(pad, dp(8), pad, dp(8));
        new AlertDialog.Builder(this)
                .setTitle(R.string.profiles_dialog_title)
                .setView(input)
                .setNegativeButton(R.string.btn_cancel, null)
                .setPositiveButton(R.string.btn_save, new DialogInterface.OnClickListener() {
                    @Override
                    public void onClick(DialogInterface dialog, int which) {
                        String name = input.getText().toString().trim();
                        if (name.length() == 0) return;
                        JSONObject extra = new JSONObject();
                        try {
                            extra.put("name", name);
                        } catch (Exception ignored) {
                        }
                        runCommand("save-profile", extra, R.string.toast_profile_saved, new Runnable() {
                            @Override
                            public void run() { fetchProfiles(); }
                        });
                    }
                })
                .show();
    }

    private void confirmDelete(final ProfileInfo profile) {
        if ("default".equals(profile.id)) return;
        new AlertDialog.Builder(this)
                .setTitle(R.string.profiles_delete_title)
                .setMessage(getString(R.string.profiles_delete_desc, profile.name))
                .setNegativeButton(R.string.btn_cancel, null)
                .setPositiveButton(R.string.btn_delete, new DialogInterface.OnClickListener() {
                    @Override
                    public void onClick(DialogInterface dialog, int which) {
                        JSONObject extra = new JSONObject();
                        try {
                            extra.put("id", profile.id);
                        } catch (Exception ignored) {
                        }
                        runCommand("delete-profile", extra, R.string.toast_profile_deleted, new Runnable() {
                            @Override
                            public void run() { fetchProfiles(); }
                        });
                    }
                })
                .show();
    }

    // ------------------------------------------------------------------------ logs --

    private void selectLogTab(String name) {
        logName = name;
        applySegment(logTabEngine, "engine".equals(name));
        applySegment(logTabTunnel, "tunnel".equals(name));
        applySegment(logTabFrag, "frag".equals(name));
        applySegment(logTabGuard, "guard".equals(name));
        loadLogsNow();
    }

    private void loadLogsNow() {
        if (!"logs".equals(page)) return;
        if (demo || prefs.configured()) fetchNow();
        else {
            logText.setText(R.string.log_offline);
            logStatus.setText("");
        }
    }

    private void renderLogs(JSONObject json) {
        JSONArray array = json == null ? null : json.optJSONArray("lines");
        List<String> lines = new ArrayList<String>();
        if (array != null) {
            for (int i = 0; i < array.length(); i++) lines.add(array.optString(i, ""));
        }
        logLines = lines;
        renderLogs();
    }

    private List<String> logLines = new ArrayList<String>();

    private void renderLogs() {
        String search = logSearch.getText().toString().trim();
        SpannableStringBuilder builder = new SpannableStringBuilder();
        int shown = 0;
        for (String line : logLines) {
            if (search.length() > 0 && line.toLowerCase(Locale.ROOT).indexOf(search.toLowerCase(Locale.ROOT)) < 0) continue;
            int start = builder.length();
            builder.append(line).append('\n');
            builder.setSpan(new ForegroundColorSpan(lineColor(line)), start, builder.length(),
                    Spannable.SPAN_EXCLUSIVE_EXCLUSIVE);
            shown++;
        }
        if (shown == 0) {
            logText.setText(R.string.log_empty);
            logStatus.setText(getString(R.string.log_lines, 0));
            return;
        }
        logText.setText(builder);
        logStatus.setText(getString(R.string.log_source, shown, logName));
    }

    private int lineColor(String line) {
        String lower = line.toLowerCase(Locale.ROOT);
        if (line.contains("[FAIL]") || lower.contains("error") || lower.contains("hata")) return red;
        if (line.contains("[WARN]")) return amber;
        if (line.contains("[ OK ]")) return mint;
        if (line.contains("====>")) return iris;
        return text2;
    }

    private void copyLogs() {
        CharSequence value = logText.getText();
        ClipboardManager clipboard = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
        if (clipboard != null) {
            clipboard.setPrimaryClip(ClipData.newPlainText("NestOfNET", value == null ? "" : value.toString()));
            toast(R.string.log_copied);
        }
    }

    // -------------------------------------------------------------------- settings --

    private void saveConnection() {
        String host = editHost.getText().toString().trim();
        int port = parsePort(editPort.getText().toString());
        prefs.saveConnection(host, port, editToken.getText().toString().trim());
        engine = null;
        offline = false;
        lastError = "";
        syncSettingsState();
        hideKeyboard();
        toast(R.string.settings_saved);
        fetchNow();
    }

    private void testConnection() {
        final String host = EngineClient.normalizeHost(editHost.getText().toString());
        final int port = parsePort(editPort.getText().toString());
        final String token = editToken.getText().toString().trim();
        if (host.length() == 0) {
            toast(R.string.settings_test_fail);
            return;
        }
        hideKeyboard();
        io.execute(new Runnable() {
            @Override
            public void run() {
                final boolean ok = new EngineClient(host, port, token).ping();
                main.post(new Runnable() {
                    @Override
                    public void run() {
                        toast(ok ? R.string.settings_test_ok : R.string.settings_test_fail);
                    }
                });
            }
        });
    }

    private int parsePort(String value) {
        try {
            int port = Integer.parseInt(value.trim());
            return port > 0 && port <= 65535 ? port : 9098;
        } catch (Exception ex) {
            return 9098;
        }
    }

    private void hideKeyboard() {
        InputMethodManager manager = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
        if (manager != null) manager.hideSoftInputFromWindow(editToken.getWindowToken(), 0);
    }

    private void changeLanguage(String language) {
        if (language.equals(Prefs.languageOf(this))) return;
        prefs.setLanguage(language);
        applySegment(langTr, "tr".equals(language));
        applySegment(langEn, "en".equals(language));
        recreate();
    }

    private void setDemo(boolean value) {
        demo = value;
        demoData = new DemoData();
        prefs.setDemo(value);
        offline = false;
        lastError = "";
        lastEventSeq = 0;
        events.clear();
        snapshot = null;
        scope = null;
        profiles = null;
        syncSettingsState();
        if (value) {
            applySnapshot(Snapshot.from(demoData.status()));
            applyTraffic(demoData.traffic());
            applyEvents(demoData.events(0));
            toast("DEMO");
        } else if (!prefs.configured()) {
            applyNoServer();
        } else {
            fetchNow();
        }
    }

    private int intervalIndex(int seconds) {
        for (int i = 0; i < REFRESH_VALUES.length; i++) {
            if (REFRESH_VALUES[i] == seconds) return i;
        }
        return 1;
    }

    // --------------------------------------------------------------------- helpers --

    private void toast(int resource) {
        toast(getString(resource));
    }

    private void toast(String message) {
        if (message == null || message.length() == 0) return;
        toast.setText(message);
        toast.setVisibility(View.VISIBLE);
        main.removeCallbacks(hideToast);
        main.postDelayed(hideToast, 2600);
    }

    private final Runnable hideToast = new Runnable() {
        @Override
        public void run() {
            toast.setVisibility(View.GONE);
        }
    };

    private void toastError(Exception ex) {
        toast(errorText(ex));
    }

    private String errorText(Exception ex) {
        if (ex instanceof EngineException) {
            EngineException engineException = (EngineException) ex;
            if (engineException.statusCode == 401) return getString(R.string.error_unauthorized);
            if (engineException.statusCode == 0) return getString(R.string.error_connect);
            return engineException.getMessage();
        }
        String message = ex == null ? "" : ex.getMessage();
        return getString(R.string.error_generic, message == null ? "" : message);
    }

    private String stateLabel(String state) {
        if ("connected".equals(state)) return getString(R.string.state_connected);
        if ("degraded".equals(state)) return getString(R.string.state_degraded);
        if ("connecting".equals(state)) return getString(R.string.state_connecting);
        if ("not_installed".equals(state)) return getString(R.string.state_not_installed);
        if ("offline".equals(state)) return getString(R.string.state_offline);
        return getString(R.string.state_disconnected);
    }

    private int stateColor(String state) {
        if ("connected".equals(state)) return mint;
        if ("degraded".equals(state)) return amber;
        if ("connecting".equals(state)) return iris;
        if ("offline".equals(state)) return red;
        if ("not_installed".equals(state)) return muted;
        return text2;
    }

    private int dp(int value) {
        return (int) (value * getResources().getDisplayMetrics().density);
    }
}
