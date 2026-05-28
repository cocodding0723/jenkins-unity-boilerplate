# Jenkins + Unity CI/CD Boilerplate

A production-ready Jenkins pipeline boilerplate for Unity projects. Supports Android, Windows, and WebGL builds with Unity Test Runner integration, license management, and optional Discord / GitHub status notifications.

---

## What This Does

- Runs Unity Test Runner (EditMode + PlayMode) before every build
- Builds Android `.apk`, Windows `.exe` (zipped), and WebGL (zipped) artifacts
- Manages Unity license activation and release automatically
- Sends build status to Discord and GitHub (both optional)
- Detects and removes stale Unity lock files between stages
- Archives Unity logs on failure for easy debugging

---

## Two Approaches

### Approach A — Local Windows Unity (Primary)

The `Jenkinsfile` targets a Jenkins agent labeled **`unity`**: a Windows machine (physical or VM) with Unity Hub and Unity Editor installed locally.

**Pros:** Full platform support (Android, Windows, WebGL), fastest builds, no Docker overhead.  
**Cons:** Requires a dedicated Windows build machine.

### Approach B — Linux Docker via game-ci (Alternative)

The commented-out section at the bottom of `Jenkinsfile` shows how to use [`unityci/editor`](https://hub.docker.com/r/unityci/editor) Docker images from the [game-ci](https://game.ci) project.

**Pros:** No Windows machine required for Android and WebGL builds; reproducible environment.  
**Cons:** Cannot build Windows `.exe`; requires license volume mount.

Both approaches can coexist: use the Windows agent for Windows builds and the Docker agent for Android/WebGL.

---

## Directory Structure

```
jenkins-unity-boilerplate/
├── Jenkinsfile                      # Main Jenkins pipeline
├── Assets/
│   └── Editor/
│       └── BuildScript.cs           # Unity build entry points called by Jenkins
├── docker/
│   ├── Dockerfile.unity-agent       # game-ci + Jenkins inbound agent image
│   └── docker-compose.yml           # Jenkins controller + Linux Docker agent
├── scripts/
│   └── setup.sh                     # Interactive setup script
└── README.md
```

---

## Prerequisites

### Windows Build Agent

| Requirement | Notes |
|---|---|
| Windows 10/11 or Windows Server 2019+ | Physical machine or VM |
| Unity Hub | [Download](https://unity.com/download) |
| Unity Editor (your target version) | Install via Unity Hub |
| Unity modules | Android Build Support, Windows Build Support (IL2CPP), WebGL Build Support |
| Git for Windows | [Download](https://git-scm.com/download/win) |
| Java 17 JRE | For Jenkins agent JAR |
| Jenkins agent JAR | Connected as permanent JNLP agent with label `unity` |

### Jenkins Controller

| Requirement | Notes |
|---|---|
| Jenkins LTS | `jenkins/jenkins:lts-jdk17` or native install |
| Plugins | Pipeline, Git, JUnit, HTML Publisher, HTTP Request, Credentials Binding, Workspace Cleanup, Timestamper |

---

## Quick Start

### 1. Clone and Run Setup

```bash
git clone https://github.com/YOUR_ORG/YOUR_REPO.git
cd jenkins-unity-boilerplate
chmod +x scripts/setup.sh
./scripts/setup.sh
```

The setup script prompts for:
- Unity version (e.g. `2022.3.61f1`)
- Project name (e.g. `MyGame`)
- Path to `Unity.exe` on your Windows build agent

It substitutes `YOUR_UNITY_VERSION`, `YOUR_PROJECT_NAME` throughout all boilerplate files.

### 2. Add BuildScript.cs to Your Unity Project

Copy `Assets/Editor/BuildScript.cs` into your Unity project at the same relative path:

```
YourUnityProject/
└── Assets/
    └── Editor/
        └── BuildScript.cs   ← copy here
```

Then in Unity: **File > Build Settings** — add all scenes you want built to the "Scenes In Build" list.

### 3. Connect Your Windows Agent to Jenkins

1. Jenkins → **Manage Jenkins** → **Nodes** → **New Node**
2. Name: any name (e.g. `unity-windows-01`)
3. Labels: `unity` (must match `agent { label 'unity' }` in `Jenkinsfile`)
4. Launch method: **Launch agent by connecting it to the controller** (JNLP)
5. On your Windows machine:
   ```powershell
   java -jar agent.jar `
       -url http://YOUR_JENKINS_URL:8080 `
       -name unity-windows-01 `
       -secret <secret-from-jenkins-node-page> `
       -workDir C:\jenkins\workspace
   ```

### 4. Configure Jenkins Credentials

See the [Credentials Table](#credentials-table) section below.

### 5. Create a Pipeline Job

1. Jenkins → **New Item** → **Pipeline**
2. Under **Pipeline**: select **Pipeline script from SCM**
3. SCM: Git — enter your repository URL
4. Script Path: `Jenkinsfile`
5. Save and click **Build Now**

---

## BuildScript.cs

### How It Works

Jenkins calls Unity in batch mode with `-executeMethod BuildScript.BuildAndroid` (or `BuildWindows` / `BuildWebGL`). Unity loads the Editor in headless mode, calls your static method, and exits. The script reads configuration from command-line arguments that Jenkins passes.

| Argument | Description | Example |
|---|---|---|
| `-outputPath` | Full output path or directory | `Builds/Android/MyGame.apk` |
| `-buildVersion` | Player version string | `1.2.3` |
| `-buildNumber` | Android versionCode / build counter | `42` |

### Customizing BuildScript.cs

**Android keystore (release signing):**
```csharp
PlayerSettings.Android.useCustomKeystore = true;
PlayerSettings.Android.keystoreName      = GetArg("-keystorePath");
PlayerSettings.Android.keystorePass      = GetArg("-keystorePass");
PlayerSettings.Android.keyaliasName      = GetArg("-keyaliasName");
PlayerSettings.Android.keyaliasPass      = GetArg("-keyaliasPass");
```

**IL2CPP + ARM64 for Android:**
```csharp
PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
```

**Development build:**
```csharp
options.options = BuildOptions.Development | BuildOptions.AllowDebugging;
```

---

## Unity License Setup

Unity requires a valid activated license even in headless batch mode.

### Personal License (Free)

**Option 1 — Activate interactively (recommended for the Windows agent):**
1. On your Windows build agent, open Unity Hub and sign in with your Unity account.
2. Activate a Personal license in Unity Hub.
3. The license file is stored at `%APPDATA%\Unity\Unity_lic.ulf`.
4. Add this file as a Jenkins **Secret file** credential with ID `unity-license-ulf`.

**Option 2 — Batch-mode activation via .ulf file:**
1. Add credentials `unity-email` and `unity-password` to Jenkins.
2. The pipeline's "Unity License Activate" stage handles activation automatically.

**Getting a .ulf file for the Docker agent:**
```bash
# On any machine with the matching Unity Editor version installed:
unity-editor -batchmode -nographics \
    -createManualActivationFile \
    -logFile /dev/stdout

# Upload the generated .alf file to:
#   https://license.unity3d.com/manual
# Download the resulting .ulf file from that site.
```

### Pro License

Add credentials `unity-serial`, `unity-email`, and `unity-password` to Jenkins.  
The pipeline calls `-serial SERIAL -username EMAIL -password PASSWORD` automatically.

> **Important:** Unity Pro allows only 2 simultaneous activations. The pipeline always calls `-returnlicense` in the `post.always` block after every build to release the activation seat.

---

## Credentials Table

Configure these in **Manage Jenkins → Credentials → System → Global credentials (unrestricted)**:

| ID | Type | Required | Description |
|---|---|---|---|
| `unity-license-ulf` | Secret file | One of the two activation methods | Personal license `.ulf` file |
| `unity-serial` | Secret text | One of the two activation methods | Unity Pro serial (`XX-XXXX-XXXX-XXXX-XXXX`) |
| `unity-email` | Secret text | If using serial or batch activation | Unity account email |
| `unity-password` | Secret text | If using serial or batch activation | Unity account password |
| `discord-webhook` | Secret text | Optional | Full Discord webhook URL |
| `github-token` | Username/Password | Optional | GitHub PAT with `repo:status` scope |

Missing optional credentials are gracefully skipped — the build will not fail because of an absent Discord webhook or GitHub token.

---

## Build Targets

The `BUILD_TARGET` pipeline parameter controls which platforms are built:

| Value | Stages Executed |
|---|---|
| `ALL` | Android + Windows + WebGL |
| `ANDROID` | Android only |
| `WINDOWS` | Windows standalone only |
| `WEBGL` | WebGL only |

**Recommended strategy:**
- Feature branches: `ANDROID` or `WEBGL` for fast feedback
- `main` / release branches: `ALL`

---

## Artifact Locations

Artifacts are archived in Jenkins and accessible from the build page:

| Platform | Artifact Path |
|---|---|
| Android | `Builds/Android/YOUR_PROJECT_NAME.apk` |
| Windows | `artifacts/Windows_<git-sha>.zip` |
| WebGL | `artifacts/WebGL_<git-sha>.zip` |
| EditMode tests | `editmode-results.xml` (NUnit XML, shown by JUnit plugin) |
| PlayMode tests | `playmode-results.xml` (NUnit XML) |
| Unity logs | `unity_*.log` (archived on every run) |

---

## Docker / game-ci Setup

To use the Linux Docker agent for Android and WebGL builds:

```bash
cd docker/

# Create the license directory and place your .ulf file
mkdir -p unity-license
cp /path/to/Unity_lic.ulf unity-license/Unity_lic.ulf

# Build the custom Unity+Jenkins agent image
docker compose build unity-agent

# Start Jenkins controller
docker compose up -d jenkins

# Retrieve the initial admin password
docker exec jenkins-controller \
    cat /var/jenkins_home/secrets/initialAdminPassword

# Open http://localhost:8080, complete setup wizard, install plugins,
# then create a node (label: unity-linux, JNLP launch method)
# and copy the generated secret token.

# Create .env file (never commit this file)
cat > .env <<EOF
JENKINS_URL=http://jenkins:8080
JENKINS_AGENT_NAME=unity-linux
JENKINS_SECRET=<paste-secret-here>
EOF

# Start the Unity agent
docker compose up -d unity-agent
```

Available game-ci image tags for common Unity versions:
```
unityci/editor:ubuntu-2022.3.61f1-base-3
unityci/editor:ubuntu-2022.3.61f1-android-3
unityci/editor:ubuntu-2022.3.61f1-webgl-3
unityci/editor:ubuntu-2022.3.61f1-windows-mono-3  (cross-compile, limited)
```

Full tag list: https://hub.docker.com/r/unityci/editor/tags  
game-ci documentation: https://game.ci/docs

---

## Troubleshooting

### "License not found" / Unity fails to start

1. Verify credentials `unity-license-ulf` or `unity-serial`/`unity-email`/`unity-password` are configured in Jenkins.
2. Check the archived `unity_activate.log` or `unity_activate_ulf.log` for details.
3. On the Windows agent, ensure no interactive Unity session is holding the license.

### "Unity is already running" / lock file error

The pipeline's `killStaleLock()` helper handles this automatically by:
- Checking `Temp\UnityLockfile` age — removes it if older than 5 minutes
- Killing background Unity processes with no main window

If the issue persists, check for zombie Unity processes on the agent machine:
```powershell
Get-Process Unity | Stop-Process -Force
Remove-Item Temp\UnityLockfile -Force -ErrorAction SilentlyContinue
```

### Android build fails with SDK/NDK error

1. In Unity Hub → Installs → your version → Add modules: reinstall **Android Build Support**.
2. In Unity: **Edit > Preferences > External Tools** — verify that "Android SDK Tools Installed with Unity" is checked.
3. For the Docker agent, specify the correct NDK version in `Dockerfile.unity-agent`.

### WebGL build fails with Emscripten / memory error

1. Install WebGL Build Support module via Unity Hub.
2. In Docker, use the `webgl` game-ci image tag instead of `android`.
3. Increase agent memory in `docker-compose.yml` (`limits.memory`).

### Build log shows nothing useful

Unity batch mode writes logs only to the `-logFile` path. The pipeline archives all `unity_*.log` files. If a stage crashes with no log, the PowerShell `Start-Process` exit code in the Jenkins console is the primary diagnostic.

### Discord notifications not sending

1. Verify the `discord-webhook` credential exists in Jenkins.
2. Install the **HTTP Request Plugin** in Jenkins (Manage Jenkins → Plugins).
3. Test the webhook URL with `curl`:
   ```bash
   curl -X POST -H "Content-Type: application/json" \
        -d '{"content":"test"}' \
        YOUR_WEBHOOK_URL
   ```

### GitHub commit status not updating

1. Verify `github-token` credential exists with a PAT that has `repo:status` scope.
2. Confirm your remote is an HTTPS URL (not SSH) — the helper parses `github.com` from the URL.

---

## Key Implementation Notes

### Why `Start-Process` Instead of Direct Invocation

PowerShell's `&` operator wraps non-zero exit codes in a `NativeCommandError`, which can lose the real exit code. `Start-Process -NoNewWindow -Wait -PassThru` returns a process object whose `.ExitCode` is the raw Unity exit code — reliable for CI failure detection.

### Exit Code 2 for Test Failures

Unity exits with code `2` when tests complete but some fail, distinct from a crash (other non-zero codes). The pipeline treats code `2` as `UNSTABLE` (test failure) rather than a hard `FAILURE` so test result XML files are still archived and displayed in the JUnit plugin.

### SHA-Based Skip

When `SKIP_IF_UNCHANGED=true`, the pipeline reads `.last-built-sha`. If the current commit SHA matches the last successful build, all build stages are skipped. Useful for pipelines triggered by polling on branches with frequent non-code commits.

### Graceful Credential Skip

All credential blocks are wrapped in `try/catch` for `hudson.AbortException`. Jenkins throws this specific exception when a credential ID is not found, so the pipeline can continue rather than fail when optional credentials (Discord, GitHub) are absent.

---

## Related Resources

- [game-ci Documentation](https://game.ci/docs)
- [game-ci Docker Images on Docker Hub](https://hub.docker.com/r/unityci/editor)
- [Unity Manual — Command Line Arguments](https://docs.unity3d.com/Manual/CommandLineArguments.html)
- [Unity Manual — Batch Mode](https://docs.unity3d.com/Manual/EditorCommandLineArguments.html)
- [Unity Test Runner Documentation](https://docs.unity3d.com/Packages/com.unity.test-framework@1.1/manual/index.html)
- [Jenkins Pipeline Syntax Reference](https://www.jenkins.io/doc/book/pipeline/syntax/)
- [Jenkins HTTP Request Plugin](https://plugins.jenkins.io/http_request/)
- [Jenkins Credentials Binding Plugin](https://plugins.jenkins.io/credentials-binding/)
