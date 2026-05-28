// =============================================================================
// Jenkins Declarative Pipeline — Unity CI/CD Boilerplate
// =============================================================================
// PRIMARY:     Windows agent (label 'unity') with local Unity Editor installed
// ALTERNATIVE: Linux Docker agent using game-ci unityci/editor image (see
//              commented section at bottom of this file)
//
// Required Jenkins credentials:
//   unity-license-ulf  (file)            — Unity personal license .ulf file
//   unity-serial       (string/secret)   — Unity Pro serial key (Pro only)
//   unity-email        (string/secret)   — Unity account email
//   unity-password     (string/secret)   — Unity account password
//   discord-webhook    (string/secret)   — Discord webhook URL (optional)
//   github-token       (username/password) — GitHub token for commit status (optional)
// =============================================================================

pipeline {
    agent {
        label 'unity'   // Windows machine with Unity Hub + Editor installed
    }

    // -------------------------------------------------------------------------
    // Parameters
    // -------------------------------------------------------------------------
    parameters {
        choice(
            name: 'BUILD_TARGET',
            choices: ['ALL', 'ANDROID', 'WINDOWS', 'WEBGL'],
            description: 'Which platform(s) to build. ALL builds every target.'
        )
        booleanParam(
            name: 'RUN_TESTS',
            defaultValue: true,
            description: 'Run Unity Test Runner (EditMode + PlayMode) before building.'
        )
        booleanParam(
            name: 'SKIP_IF_UNCHANGED',
            defaultValue: false,
            description: 'Skip build stages if Git SHA matches last successful build.'
        )
    }

    // -------------------------------------------------------------------------
    // Environment
    // -------------------------------------------------------------------------
    environment {
        // Path to Unity Editor executable on the Windows agent
        UNITY_EXE       = 'C:\\Program Files\\Unity\\Hub\\Editor\\YOUR_UNITY_VERSION\\Editor\\Unity.exe'
        // Output directory (relative to workspace)
        BUILD_OUTPUT    = 'Builds'
        // Unity project path (. = root of workspace)
        UNITY_PROJECT_PATH = '.'
        // Log file for Unity batch mode output
        UNITY_LOG       = 'unity_build.log'
        // Artifact staging folder
        ARTIFACTS_DIR   = 'artifacts'
    }

    options {
        timestamps()
        timeout(time: 2, unit: 'HOURS')
        buildDiscarder(logRotator(numToKeepStr: '20', artifactNumToKeepStr: '10'))
        disableConcurrentBuilds()
    }

    // =========================================================================
    // STAGES
    // =========================================================================
    stages {

        // ---------------------------------------------------------------------
        // Stage 1: Checkout & Metadata
        // ---------------------------------------------------------------------
        stage('Checkout') {
            steps {
                checkout scm

                script {
                    // Capture short Git SHA for artifact labeling & status reporting
                    env.GIT_SHA = powershell(
                        returnStdout: true,
                        script: 'git rev-parse --short HEAD'
                    ).trim()

                    env.GIT_BRANCH_NAME = powershell(
                        returnStdout: true,
                        script: 'git rev-parse --abbrev-ref HEAD'
                    ).trim()

                    // Read Unity version from project
                    def versionFile = 'ProjectSettings/ProjectVersion.txt'
                    if (fileExists(versionFile)) {
                        def versionContent = readFile(versionFile)
                        def match = versionContent =~ /m_EditorVersion:\s+(\S+)/
                        if (match) {
                            env.UNITY_VERSION = match[0][1]
                            echo "Detected Unity version: ${env.UNITY_VERSION}"
                        }
                    }

                    echo "Branch : ${env.GIT_BRANCH_NAME}"
                    echo "SHA    : ${env.GIT_SHA}"

                    // SHA-based skip: check if last build used same commit
                    if (params.SKIP_IF_UNCHANGED) {
                        def shaFile = '.last-built-sha'
                        if (fileExists(shaFile)) {
                            def lastSha = readFile(shaFile).trim()
                            if (lastSha == env.GIT_SHA) {
                                echo "No changes since last build (${env.GIT_SHA}). Marking SKIP."
                                env.BUILD_SKIPPED = 'true'
                                currentBuild.description = "Skipped (unchanged) @ ${env.GIT_SHA}"
                            }
                        }
                    }

                    // Set GitHub pending status
                    githubStatus('pending', 'Build started')

                    // Ensure output directories exist
                    powershell '''
                        $ErrorActionPreference = 'Stop'
                        $dirs = @($env:BUILD_OUTPUT, $env:ARTIFACTS_DIR,
                                  "$env:BUILD_OUTPUT\\Android",
                                  "$env:BUILD_OUTPUT\\Windows",
                                  "$env:BUILD_OUTPUT\\WebGL")
                        foreach ($d in $dirs) {
                            if (-not (Test-Path $d)) {
                                New-Item -ItemType Directory -Force -Path $d | Out-Null
                            }
                        }
                    '''
                }
            }
        }

        // ---------------------------------------------------------------------
        // Stage 2: License Activation
        // ---------------------------------------------------------------------
        stage('Unity License Activate') {
            when {
                expression { env.BUILD_SKIPPED != 'true' }
            }
            steps {
                script {
                    // Attempt Pro serial activation first, fall back to .ulf personal license
                    def activated = false

                    // --- Option A: Pro license via serial / email / password ---
                    try {
                        withCredentials([
                            string(credentialsId: 'unity-serial',   variable: 'UNITY_SERIAL'),
                            string(credentialsId: 'unity-email',    variable: 'UNITY_EMAIL'),
                            string(credentialsId: 'unity-password', variable: 'UNITY_PASSWORD')
                        ]) {
                            echo 'Activating Unity Pro license via serial...'
                            powershell '''
                                $ErrorActionPreference = 'Stop'
                                $logFile = "unity_activate.log"
                                $proc = Start-Process -FilePath $env:UNITY_EXE `
                                    -ArgumentList @(
                                        "-batchmode", "-nographics", "-quit",
                                        "-serial",   $env:UNITY_SERIAL,
                                        "-username", $env:UNITY_EMAIL,
                                        "-password", $env:UNITY_PASSWORD,
                                        "-logFile",  $logFile
                                    ) `
                                    -NoNewWindow -Wait -PassThru
                                if ($proc.ExitCode -ne 0) {
                                    Write-Host "--- Unity activation log (last 30 lines) ---"
                                    if (Test-Path $logFile) {
                                        Get-Content $logFile -Tail 30
                                    }
                                    throw "Unity Pro license activation failed (exit $($proc.ExitCode))"
                                }
                                Write-Host "Unity Pro license activated successfully."
                            '''
                            activated = true
                        }
                    } catch (hudson.AbortException e) {
                        // Credential not configured — skip Pro activation
                        echo "unity-serial credential not found; skipping Pro activation."
                    } catch (Exception e) {
                        echo "Pro license activation failed: ${e.message}"
                    }

                    // --- Option B: Personal license via .ulf file ---
                    if (!activated) {
                        try {
                            withCredentials([
                                file(credentialsId: 'unity-license-ulf', variable: 'UNITY_LICENSE_FILE')
                            ]) {
                                echo 'Activating Unity personal license via .ulf file...'
                                powershell '''
                                    $ErrorActionPreference = 'Stop'
                                    $logFile = "unity_activate_ulf.log"

                                    # Copy license file to well-known location Unity checks
                                    $licDir = "$env:APPDATA\\Unity"
                                    if (-not (Test-Path $licDir)) {
                                        New-Item -ItemType Directory -Force -Path $licDir | Out-Null
                                    }
                                    Copy-Item -Path $env:UNITY_LICENSE_FILE `
                                              -Destination "$licDir\\Unity_lic.ulf" -Force

                                    $proc = Start-Process -FilePath $env:UNITY_EXE `
                                        -ArgumentList @(
                                            "-batchmode", "-nographics", "-quit",
                                            "-manualLicenseFile", $env:UNITY_LICENSE_FILE,
                                            "-logFile", $logFile
                                        ) `
                                        -NoNewWindow -Wait -PassThru

                                    # Exit code 1 is acceptable for manual license (Unity quirk)
                                    if ($proc.ExitCode -notin @(0,1)) {
                                        Write-Host "--- Unity activation log (last 30 lines) ---"
                                        if (Test-Path $logFile) {
                                            Get-Content $logFile -Tail 30
                                        }
                                        throw "Unity personal license activation failed (exit $($proc.ExitCode))"
                                    }
                                    Write-Host "Unity personal license activated."
                                '''
                                activated = true
                            }
                        } catch (hudson.AbortException e) {
                            echo "unity-license-ulf credential not found; skipping personal activation."
                        } catch (Exception e) {
                            echo "Personal license activation failed: ${e.message}"
                        }
                    }

                    if (!activated) {
                        echo "WARNING: No Unity license credentials configured. Continuing without activation."
                        echo "Build may fail if Unity requires a license on this machine."
                    }
                }
            }
        }

        // ---------------------------------------------------------------------
        // Stage 3: Run Tests — EditMode
        // ---------------------------------------------------------------------
        stage('Run Tests (EditMode)') {
            when {
                allOf {
                    expression { params.RUN_TESTS == true }
                    expression { env.BUILD_SKIPPED != 'true' }
                }
            }
            steps {
                script {
                    // Kill stale Unity lock if present
                    killStaleLock()
                }
                powershell '''
                    $ErrorActionPreference = 'Stop'
                    $resultsFile = "editmode-results.xml"
                    $logFile     = "unity_editmode_test.log"

                    Write-Host "Running EditMode tests..."
                    $proc = Start-Process -FilePath $env:UNITY_EXE `
                        -ArgumentList @(
                            "-batchmode", "-nographics",
                            "-projectPath", $env:UNITY_PROJECT_PATH,
                            "-runTests",
                            "-testPlatform", "EditMode",
                            "-testResults",  $resultsFile,
                            "-logFile",      $logFile
                        ) `
                        -NoNewWindow -Wait -PassThru

                    Write-Host "EditMode test process exited with code: $($proc.ExitCode)"
                    if (Test-Path $logFile) {
                        Write-Host "--- EditMode Test Log (last 60 lines) ---"
                        Get-Content $logFile -Tail 60
                    }

                    # Exit code 2 = test failures (still want to archive results)
                    if ($proc.ExitCode -notin @(0, 2)) {
                        throw "Unity EditMode test runner crashed (exit $($proc.ExitCode))"
                    }
                '''
            }
            post {
                always {
                    // Archive raw XML
                    archiveArtifacts artifacts: 'editmode-results.xml', allowEmptyArchive: true
                    // Publish NUnit results
                    junit testResults: 'editmode-results.xml', allowEmptyResults: true
                }
            }
        }

        // ---------------------------------------------------------------------
        // Stage 4: Run Tests — PlayMode
        // ---------------------------------------------------------------------
        stage('Run Tests (PlayMode)') {
            when {
                allOf {
                    expression { params.RUN_TESTS == true }
                    expression { env.BUILD_SKIPPED != 'true' }
                }
            }
            steps {
                script {
                    killStaleLock()
                }
                powershell '''
                    $ErrorActionPreference = 'Stop'
                    $resultsFile = "playmode-results.xml"
                    $logFile     = "unity_playmode_test.log"

                    Write-Host "Running PlayMode tests..."
                    $proc = Start-Process -FilePath $env:UNITY_EXE `
                        -ArgumentList @(
                            "-batchmode", "-nographics",
                            "-projectPath", $env:UNITY_PROJECT_PATH,
                            "-runTests",
                            "-testPlatform", "PlayMode",
                            "-testResults",  $resultsFile,
                            "-logFile",      $logFile
                        ) `
                        -NoNewWindow -Wait -PassThru

                    Write-Host "PlayMode test process exited with code: $($proc.ExitCode)"
                    if (Test-Path $logFile) {
                        Write-Host "--- PlayMode Test Log (last 60 lines) ---"
                        Get-Content $logFile -Tail 60
                    }

                    if ($proc.ExitCode -notin @(0, 2)) {
                        throw "Unity PlayMode test runner crashed (exit $($proc.ExitCode))"
                    }
                '''
            }
            post {
                always {
                    archiveArtifacts artifacts: 'playmode-results.xml', allowEmptyArchive: true
                    junit testResults: 'playmode-results.xml', allowEmptyResults: true
                }
            }
        }

        // ---------------------------------------------------------------------
        // Stage 5: Build Android
        // ---------------------------------------------------------------------
        stage('Build Android') {
            when {
                allOf {
                    expression { env.BUILD_SKIPPED != 'true' }
                    expression { params.BUILD_TARGET == 'ALL' || params.BUILD_TARGET == 'ANDROID' }
                }
            }
            steps {
                script {
                    killStaleLock()
                }
                powershell '''
                    $ErrorActionPreference = 'Stop'
                    $outputPath = "$env:BUILD_OUTPUT\\Android\\YOUR_PROJECT_NAME.apk"
                    $logFile    = "unity_android_build.log"

                    Write-Host "Building Android -> $outputPath"
                    $proc = Start-Process -FilePath $env:UNITY_EXE `
                        -ArgumentList @(
                            "-batchmode", "-nographics", "-quit",
                            "-projectPath",   $env:UNITY_PROJECT_PATH,
                            "-executeMethod", "BuildScript.BuildAndroid",
                            "-outputPath",    $outputPath,
                            "-buildVersion",  $env:BUILD_VERSION,
                            "-buildNumber",   $env:BUILD_NUMBER,
                            "-logFile",       $logFile
                        ) `
                        -NoNewWindow -Wait -PassThru

                    Write-Host "Android build exited with code: $($proc.ExitCode)"
                    if (Test-Path $logFile) {
                        Write-Host "--- Android Build Log (last 60 lines) ---"
                        Get-Content $logFile -Tail 60
                    }

                    if ($proc.ExitCode -ne 0) {
                        throw "Android build FAILED (exit $($proc.ExitCode))"
                    }
                    Write-Host "Android build SUCCESS: $outputPath"
                '''
            }
            post {
                success {
                    archiveArtifacts artifacts: 'Builds/Android/*.apk', allowEmptyArchive: true
                }
                always {
                    archiveArtifacts artifacts: 'unity_android_build.log', allowEmptyArchive: true
                }
            }
        }

        // ---------------------------------------------------------------------
        // Stage 6: Build Windows
        // ---------------------------------------------------------------------
        stage('Build Windows') {
            when {
                allOf {
                    expression { env.BUILD_SKIPPED != 'true' }
                    expression { params.BUILD_TARGET == 'ALL' || params.BUILD_TARGET == 'WINDOWS' }
                }
            }
            steps {
                script {
                    killStaleLock()
                }
                powershell '''
                    $ErrorActionPreference = 'Stop'
                    $outputDir  = "$env:BUILD_OUTPUT\\Windows"
                    $outputPath = "$outputDir\\YOUR_PROJECT_NAME.exe"
                    $logFile    = "unity_windows_build.log"

                    Write-Host "Building Windows -> $outputPath"
                    $proc = Start-Process -FilePath $env:UNITY_EXE `
                        -ArgumentList @(
                            "-batchmode", "-nographics", "-quit",
                            "-projectPath",   $env:UNITY_PROJECT_PATH,
                            "-executeMethod", "BuildScript.BuildWindows",
                            "-outputPath",    $outputPath,
                            "-buildVersion",  $env:BUILD_VERSION,
                            "-buildNumber",   $env:BUILD_NUMBER,
                            "-logFile",       $logFile
                        ) `
                        -NoNewWindow -Wait -PassThru

                    Write-Host "Windows build exited with code: $($proc.ExitCode)"
                    if (Test-Path $logFile) {
                        Write-Host "--- Windows Build Log (last 60 lines) ---"
                        Get-Content $logFile -Tail 60
                    }

                    if ($proc.ExitCode -ne 0) {
                        throw "Windows build FAILED (exit $($proc.ExitCode))"
                    }

                    # Zip the output directory for archiving
                    $zipPath = "$env:ARTIFACTS_DIR\\Windows_${env:GIT_SHA}.zip"
                    Compress-Archive -Path "$outputDir\\*" -DestinationPath $zipPath -Force
                    Write-Host "Windows build zipped: $zipPath"
                '''
            }
            post {
                always {
                    archiveArtifacts artifacts: 'artifacts/Windows_*.zip', allowEmptyArchive: true
                    archiveArtifacts artifacts: 'unity_windows_build.log', allowEmptyArchive: true
                }
            }
        }

        // ---------------------------------------------------------------------
        // Stage 7: Build WebGL
        // ---------------------------------------------------------------------
        stage('Build WebGL') {
            when {
                allOf {
                    expression { env.BUILD_SKIPPED != 'true' }
                    expression { params.BUILD_TARGET == 'ALL' || params.BUILD_TARGET == 'WEBGL' }
                }
            }
            steps {
                script {
                    killStaleLock()
                }
                powershell '''
                    $ErrorActionPreference = 'Stop'
                    $outputDir = "$env:BUILD_OUTPUT\\WebGL"
                    $logFile   = "unity_webgl_build.log"

                    Write-Host "Building WebGL -> $outputDir"
                    $proc = Start-Process -FilePath $env:UNITY_EXE `
                        -ArgumentList @(
                            "-batchmode", "-nographics", "-quit",
                            "-projectPath",   $env:UNITY_PROJECT_PATH,
                            "-executeMethod", "BuildScript.BuildWebGL",
                            "-outputPath",    $outputDir,
                            "-buildVersion",  $env:BUILD_VERSION,
                            "-buildNumber",   $env:BUILD_NUMBER,
                            "-logFile",       $logFile
                        ) `
                        -NoNewWindow -Wait -PassThru

                    Write-Host "WebGL build exited with code: $($proc.ExitCode)"
                    if (Test-Path $logFile) {
                        Write-Host "--- WebGL Build Log (last 60 lines) ---"
                        Get-Content $logFile -Tail 60
                    }

                    if ($proc.ExitCode -ne 0) {
                        throw "WebGL build FAILED (exit $($proc.ExitCode))"
                    }

                    # Zip the WebGL output
                    $zipPath = "$env:ARTIFACTS_DIR\\WebGL_${env:GIT_SHA}.zip"
                    Compress-Archive -Path "$outputDir\\*" -DestinationPath $zipPath -Force
                    Write-Host "WebGL build zipped: $zipPath"
                '''
            }
            post {
                always {
                    archiveArtifacts artifacts: 'artifacts/WebGL_*.zip', allowEmptyArchive: true
                    archiveArtifacts artifacts: 'unity_webgl_build.log', allowEmptyArchive: true
                }
            }
        }

    } // end stages

    // =========================================================================
    // POST ACTIONS
    // =========================================================================
    post {
        always {
            // Release Unity license — must run regardless of build result
            script {
                try {
                    powershell '''
                        $ErrorActionPreference = 'Stop'
                        $logFile = "unity_returnlicense.log"
                        Write-Host "Returning Unity license..."
                        $proc = Start-Process -FilePath $env:UNITY_EXE `
                            -ArgumentList @(
                                "-batchmode", "-nographics", "-quit",
                                "-returnlicense",
                                "-logFile", $logFile
                            ) `
                            -NoNewWindow -Wait -PassThru
                        Write-Host "License return exited with code: $($proc.ExitCode)"
                        if (Test-Path $logFile) {
                            Get-Content $logFile -Tail 20
                        }
                    '''
                } catch (Exception e) {
                    echo "License release failed (non-fatal): ${e.message}"
                }
            }

            // Archive all remaining unity logs
            archiveArtifacts artifacts: 'unity_*.log', allowEmptyArchive: true

            // Clean workspace on success / abort — keep on failure for debugging
            cleanWs(
                cleanWhenSuccess: true,
                cleanWhenFailure: false,
                cleanWhenAborted: true,
                deleteDirs: true,
                patterns: [
                    [pattern: 'Builds/**',    type: 'INCLUDE'],
                    [pattern: 'artifacts/**', type: 'INCLUDE'],
                    [pattern: 'unity_*.log',  type: 'INCLUDE']
                ]
            )
        }

        success {
            script {
                // Persist SHA so next run can detect no-change
                writeFile file: '.last-built-sha', text: env.GIT_SHA ?: ''

                githubStatus('success', 'All builds passed')
                discordNotify(
                    color: 0x00CC66,
                    title: "BUILD SUCCESS — ${env.JOB_NAME}",
                    message: "Branch: `${env.GIT_BRANCH_NAME}` | SHA: `${env.GIT_SHA}`\n" +
                             "Target: `${params.BUILD_TARGET}` | Build #${env.BUILD_NUMBER}\n" +
                             "[View Build](${env.BUILD_URL})"
                )
            }
        }

        failure {
            script {
                githubStatus('failure', 'Build failed')
                discordNotify(
                    color: 0xFF3333,
                    title: "BUILD FAILED — ${env.JOB_NAME}",
                    message: "Branch: `${env.GIT_BRANCH_NAME}` | SHA: `${env.GIT_SHA}`\n" +
                             "Target: `${params.BUILD_TARGET}` | Build #${env.BUILD_NUMBER}\n" +
                             "[View Build](${env.BUILD_URL})"
                )
            }
        }

        unstable {
            script {
                githubStatus('failure', 'Tests failed')
                discordNotify(
                    color: 0xFFAA00,
                    title: "BUILD UNSTABLE (Test Failures) — ${env.JOB_NAME}",
                    message: "Branch: `${env.GIT_BRANCH_NAME}` | SHA: `${env.GIT_SHA}`\n" +
                             "Target: `${params.BUILD_TARGET}` | Build #${env.BUILD_NUMBER}\n" +
                             "[View Build](${env.BUILD_URL})"
                )
            }
        }
    }
}

// =============================================================================
// HELPER FUNCTIONS
// =============================================================================

/**
 * Kill stale Unity Editor processes and remove the lock file so a fresh
 * Unity batch-mode invocation can start cleanly.
 */
def killStaleLock() {
    powershell '''
        $lockFile = "Temp\\UnityLockfile"
        if (Test-Path $lockFile) {
            $lockAge = (Get-Date) - (Get-Item $lockFile).LastWriteTime
            if ($lockAge.TotalMinutes -gt 5) {
                Write-Host "Removing stale Unity lockfile (age: $([int]$lockAge.TotalMinutes) min)"
                Remove-Item $lockFile -Force -ErrorAction SilentlyContinue
            }
        }
        # Kill any lingering headless Unity processes (safe in CI)
        Get-Process -Name "Unity" -ErrorAction SilentlyContinue |
            Where-Object { $_.MainWindowTitle -eq "" } |
            ForEach-Object {
                Write-Host "Killing background Unity PID $($_.Id)"
                $_ | Stop-Process -Force
            }
    '''
}

/**
 * Post a Discord embed notification.
 * Gracefully no-ops if 'discord-webhook' credential is not configured.
 *
 * @param args  Map with keys: color (int), title (String), message (String)
 */
def discordNotify(Map args) {
    try {
        withCredentials([string(credentialsId: 'discord-webhook', variable: 'DISCORD_URL')]) {
            def payload = groovy.json.JsonOutput.toJson([
                embeds: [[
                    title      : args.title,
                    description: args.message,
                    color      : args.color,
                    footer     : [text: "Jenkins • ${new Date().format('yyyy-MM-dd HH:mm')} UTC"]
                ]]
            ])
            httpRequest(
                url               : env.DISCORD_URL,
                httpMode          : 'POST',
                contentType       : 'APPLICATION_JSON',
                requestBody       : payload,
                validResponseCodes: '200:204',
                quiet             : true
            )
        }
    } catch (hudson.AbortException e) {
        echo 'discord-webhook credential not configured — skipping Discord notification.'
    } catch (Exception e) {
        echo "Discord notification failed (non-fatal): ${e.message}"
    }
}

/**
 * Update GitHub commit status.
 * Gracefully no-ops if 'github-token' credential is not configured.
 *
 * @param state    'pending' | 'success' | 'failure' | 'error'
 * @param desc     Short description string
 */
def githubStatus(String state, String desc) {
    try {
        def repoUrl  = scm.getUserRemoteConfigs()[0].getUrl()
        def repoPath = repoUrl.replaceAll(/.*github\.com[\/:]/, '').replaceAll(/\.git$/, '')

        withCredentials([
            usernamePassword(
                credentialsId   : 'github-token',
                usernameVariable: 'GH_USER',
                passwordVariable: 'GH_TOKEN'
            )
        ]) {
            def payload = groovy.json.JsonOutput.toJson([
                state      : state,
                target_url : env.BUILD_URL,
                description: desc,
                context    : "ci/jenkins/${env.JOB_BASE_NAME}"
            ])
            httpRequest(
                url               : "https://api.github.com/repos/${repoPath}/statuses/${env.GIT_SHA}",
                httpMode          : 'POST',
                contentType       : 'APPLICATION_JSON',
                customHeaders     : [[name: 'Authorization', value: "token ${env.GH_TOKEN}"]],
                requestBody       : payload,
                validResponseCodes: '200:201',
                quiet             : true
            )
        }
    } catch (hudson.AbortException e) {
        echo 'github-token credential not configured — skipping GitHub status update.'
    } catch (Exception e) {
        echo "GitHub status update failed (non-fatal): ${e.message}"
    }
}

// =============================================================================
// ALTERNATIVE: LINUX DOCKER AGENT (game-ci / unityci/editor)
// =============================================================================
// Uncomment and adapt the block below to use Docker-based Unity builds instead
// of (or in addition to) the local Windows agent.
//
// NOTE: You must supply a valid Unity license. For personal licenses, mount the
//       .ulf file via a Docker volume or Jenkins file credential.
//
// pipeline {
//     agent none   // per-stage agents
//
//     stages {
//         stage('Build Android (Docker)') {
//             agent {
//                 docker {
//                     image 'unityci/editor:ubuntu-YOUR_UNITY_VERSION-android-3'
//                     label 'docker-linux'
//                     args  '--volume /srv/unity-license/Unity_lic.ulf:/root/.local/share/unity3d/Unity/Unity_lic.ulf:ro'
//                 }
//             }
//             steps {
//                 sh '''
//                     # Activate license inside container
//                     unity-editor -batchmode -nographics -quit \
//                         -manualLicenseFile /root/.local/share/unity3d/Unity/Unity_lic.ulf \
//                         -logFile /dev/stdout || true
//
//                     # Build
//                     unity-editor -batchmode -nographics -quit \
//                         -projectPath . \
//                         -executeMethod BuildScript.BuildAndroid \
//                         -outputPath Builds/Android/YOUR_PROJECT_NAME.apk \
//                         -buildNumber ${BUILD_NUMBER} \
//                         -logFile /dev/stdout
//                 '''
//             }
//         }
//     }
// }
//
// Available game-ci images: https://game.ci/docs/docker/versions
// Example tags:
//   unityci/editor:ubuntu-2022.3.61f1-base-3
//   unityci/editor:ubuntu-2022.3.61f1-android-3
//   unityci/editor:ubuntu-2022.3.61f1-webgl-3
//   unityci/editor:ubuntu-2022.3.61f1-windows-mono-3   (cross-compile, limited)
// =============================================================================
