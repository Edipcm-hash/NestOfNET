package com.nestofnet.mobile.model;

/** One scope entry as the Windows engine reports it. */
public final class ScopeProfile {

    public String id = "";
    public String kind = "custom";
    public String name = "";
    public String exe = "";
    public String family = "";
    public boolean enabled;
    public int processCount;
    public int domainCount;
    public String summary = "";

    public boolean builtin() {
        return "builtin".equals(kind) || "browser".equals(kind);
    }
}
