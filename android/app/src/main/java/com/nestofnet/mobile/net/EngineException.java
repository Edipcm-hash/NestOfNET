package com.nestofnet.mobile.net;

import java.io.IOException;

/** HTTP/parse failure from the Windows control API, with enough detail for the UI. */
public final class EngineException extends IOException {

    public final int statusCode;

    public EngineException(int statusCode, String message) {
        super(message);
        this.statusCode = statusCode;
    }

    public EngineException(String message, Throwable cause) {
        super(message, cause);
        this.statusCode = 0;
    }

    public boolean unauthorized() {
        return statusCode == 401;
    }
}
