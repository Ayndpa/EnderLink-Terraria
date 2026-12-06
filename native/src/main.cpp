// enderlink-bridge: process entry. Talks to the game over stdin / stdout, one line per message.
//
// stdin  (game -> bridge):  "cfg key=value" lines, then "start", then commands (see RunCommand in pump.cpp).
//                           EOF (the game exited or crashed) stops the bridge: the lobby is destroyed and we exit.
// stdout (bridge -> game):  <type>\t<field>\t<field>..., with \\ \t \n escaped inside fields (see Emit in core.cpp)
//   V\t<version>                     once, right away
//   L\t<message>                     log line
//   S\t<state>                       panel state ("key\tvalue" lines), sent when it changes
//   E\t<kind>\t<title>\t<body>       toast
//   J\t<port>\t<title>               a room the player asked to join was found: connect to 127.0.0.1:<port>

#include "bridge.h"

#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#else
#include <csignal>
#endif
#ifdef __APPLE__
#include <CoreFoundation/CoreFoundation.h>
#endif

static bool ReadLine(std::string &out) {
    out.clear();
    int c;
    while ((c = fgetc(stdin)) != EOF) {
        if (c == '\n') break;
        if (c != '\r') out.push_back((char)c);
    }
    return c != EOF || !out.empty();
}

// Reads stdin until the game is gone, then stops EOS; returns the exit code.
static int Run() {
    std::string line;
    bool started = false;
    while (ReadLine(line)) {
        if (!started) {
            if (line.compare(0, 4, "cfg ") == 0) {
                size_t eq = line.find('=', 4);
                if (eq != std::string::npos) g_cfg[line.substr(4, eq - 4)] = line.substr(eq + 1);
            } else if (line == "start") {
                started = StartImpl();
                if (!started) return 1;
            }
            continue;
        }
        if (line == "quit") break;
        if (line.empty()) continue;
        std::lock_guard<std::mutex> lk(g_mx);
        g_commands.push_back(line);
    }
    // stdin closed: the game is gone
    g_running = false;
    // Bounded wait: an EOS call can block for good (macOS: EOS_Connect_CreateDeviceId waiting on a keychain prompt
    // nobody answers), and the bridge must not outlive the game. Leaving the lobby normally takes well under a second.
    for (int i = 0; i < 1000 && started && !g_pumpExited; i++) SleepUs(10000);
    if (started && !g_pumpExited) {
        LogFile("shutdown: EOS thread did not stop within 10s, exiting anyway");
        if (g_logFile) fclose(g_logFile);
        fflush(stdout);
        _exit(0);
    }
    if (g_pumpThread.joinable()) g_pumpThread.join();
    if (g_logFile) fclose(g_logFile);
    return 0;
}

int main() {
#ifdef _WIN32
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);
#else
    // macOS (tModLoader): a write to a closed socket or to the game's closed pipe must fail, not kill the bridge
    signal(SIGPIPE, SIG_IGN);
#endif
    setvbuf(stdout, nullptr, _IOFBF, 1 << 16);
    Emit('V', {kVersion});
#ifdef __APPLE__
    // The macOS EOS SDK needs a running main thread: it finishes work on the main dispatch queue (keychain access for
    // the device ID) and its HTTP requests (NSURLConnection) on the main run loop. With the main thread blocked
    // reading stdin, login never completes. So the main thread runs the run loop (which also drains the main queue)
    // and stdin is read on another thread, which ends the process.
    std::thread([] {
        int rc = Run();
        fflush(stdout);
        _exit(rc);
    }).detach();
    // a run loop with no sources returns at once: keep an idle timer in it
    CFRunLoopTimerRef keepAlive = CFRunLoopTimerCreate(nullptr, CFAbsoluteTimeGetCurrent() + 3600, 3600, 0, 0,
                                                       [](CFRunLoopTimerRef, void *) {}, nullptr);
    CFRunLoopAddTimer(CFRunLoopGetMain(), keepAlive, kCFRunLoopCommonModes);
    for (;;) CFRunLoopRun();
#else
    return Run();
#endif
}
