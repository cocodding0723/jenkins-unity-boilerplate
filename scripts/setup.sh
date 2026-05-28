#!/usr/bin/env bash
# =============================================================================
# setup.sh — Interactive setup script for jenkins-unity-boilerplate
# =============================================================================
# Usage:
#   chmod +x scripts/setup.sh
#   ./scripts/setup.sh
#
# What this script does:
#   1. Prompts for project-specific values (Unity version, exe path, project name)
#   2. Substitutes placeholders in Jenkinsfile, BuildScript.cs, Dockerfile, etc.
#   3. Prints a summary of required Jenkins credentials to configure manually
#   4. Prints agent label requirements
# =============================================================================

set -euo pipefail

# Color codes
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
CYAN='\033[0;36m'
BOLD='\033[1m'
NC='\033[0m'

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
JENKINSFILE="${REPO_ROOT}/Jenkinsfile"
BUILDSCRIPT="${REPO_ROOT}/Assets/Editor/BuildScript.cs"
DOCKERFILE="${REPO_ROOT}/docker/Dockerfile.unity-agent"
COMPOSE_FILE="${REPO_ROOT}/docker/docker-compose.yml"

# =============================================================================
# Banner
# =============================================================================
echo ""
echo -e "${CYAN}${BOLD}============================================================${NC}"
echo -e "${CYAN}${BOLD}  Jenkins + Unity CI/CD Boilerplate — Setup${NC}"
echo -e "${CYAN}${BOLD}============================================================${NC}"
echo ""

# =============================================================================
# Helper functions
# =============================================================================
prompt() {
    local var_name="$1"
    local prompt_text="$2"
    local default_value="${3:-}"
    local result

    if [[ -n "${default_value}" ]]; then
        read -rp "$(echo -e "${YELLOW}${prompt_text} [${default_value}]: ${NC}")" result
        result="${result:-${default_value}}"
    else
        read -rp "$(echo -e "${YELLOW}${prompt_text}: ${NC}")" result
        while [[ -z "${result}" ]]; do
            echo -e "${RED}This field is required.${NC}"
            read -rp "$(echo -e "${YELLOW}${prompt_text}: ${NC}")" result
        done
    fi

    # Use printf to avoid subshell issues with special characters
    printf -v "${var_name}" '%s' "${result}"
}

replace_in_file() {
    local file="$1"
    local search="$2"
    local replace="$3"

    if [[ ! -f "${file}" ]]; then
        echo -e "${RED}  WARNING: File not found: ${file}${NC}"
        return 0
    fi

    # Handles both macOS (BSD sed) and Linux (GNU sed)
    if sed --version >/dev/null 2>&1; then
        sed -i "s|${search}|${replace}|g" "${file}"
    else
        sed -i '' "s|${search}|${replace}|g" "${file}"
    fi
}

# =============================================================================
# Step 1: Gather inputs
# =============================================================================
echo -e "${BOLD}Step 1: Project Configuration${NC}"
echo ""

prompt UNITY_VERSION \
    "Unity version (e.g. 2022.3.61f1)" \
    "2022.3.61f1"

prompt PROJECT_NAME \
    "Project name (used in artifact filenames, e.g. MyGame)" \
    "MyGame"

DEFAULT_EXE="C:/Program Files/Unity/Hub/Editor/${UNITY_VERSION}/Editor/Unity.exe"
prompt UNITY_EXE_PATH \
    "Path to Unity.exe on the Windows build agent" \
    "${DEFAULT_EXE}"

echo ""
echo -e "${BOLD}Step 2: Applying substitutions...${NC}"

# =============================================================================
# Step 2: Substitute placeholders in boilerplate files
# =============================================================================

# --- Jenkinsfile ---
replace_in_file "${JENKINSFILE}" "YOUR_UNITY_VERSION" "${UNITY_VERSION}"
replace_in_file "${JENKINSFILE}" "YOUR_PROJECT_NAME"  "${PROJECT_NAME}"
echo -e "  ${GREEN}[OK]${NC} Jenkinsfile — UNITY_VERSION, PROJECT_NAME"

# --- BuildScript.cs ---
replace_in_file "${BUILDSCRIPT}" "YOUR_PROJECT_NAME" "${PROJECT_NAME}"
echo -e "  ${GREEN}[OK]${NC} Assets/Editor/BuildScript.cs — PROJECT_NAME"

# --- Dockerfile ---
replace_in_file "${DOCKERFILE}" "YOUR_UNITY_VERSION" "${UNITY_VERSION}"
replace_in_file "${DOCKERFILE}" "YOUR_PROJECT_NAME"  "${PROJECT_NAME}"
echo -e "  ${GREEN}[OK]${NC} docker/Dockerfile.unity-agent — UNITY_VERSION, PROJECT_NAME"

# --- docker-compose.yml ---
replace_in_file "${COMPOSE_FILE}" "2022.3.61f1" "${UNITY_VERSION}"
echo -e "  ${GREEN}[OK]${NC} docker/docker-compose.yml — UNITY_VERSION"

echo ""

# =============================================================================
# Step 3: Jenkins credentials table
# =============================================================================
echo -e "${BOLD}Step 3: Jenkins Credentials to Configure${NC}"
echo -e "  Path: Manage Jenkins > Credentials > System > Global credentials"
echo ""
echo -e "${CYAN}  ID                   Type                 Description${NC}"
echo -e "${CYAN}  -------------------  -------------------  ----------------------------${NC}"
echo -e "  unity-license-ulf    Secret file          Unity .ulf license file"
echo -e "                                            (personal license only)"
echo -e "  unity-serial         Secret text          Unity Pro serial key"
echo -e "                                            (skip if using personal license)"
echo -e "  unity-email          Secret text          Unity account email"
echo -e "  unity-password       Secret text          Unity account password"
echo -e "  discord-webhook      Secret text          Discord webhook URL (optional)"
echo -e "  github-token         Username/Password    GitHub PAT for commit status"
echo -e "                                            (optional)"
echo ""

# =============================================================================
# Step 4: Agent label requirements
# =============================================================================
echo -e "${BOLD}Step 4: Jenkins Agent Requirements${NC}"
echo ""

echo -e "${YELLOW}  Primary build agent (Jenkins node label: 'unity'):${NC}"
echo -e "    Platform   : Windows (physical machine or VM)"
echo -e "    Unity Hub  : installed"
echo -e "    Unity ${UNITY_VERSION} modules required:"
echo -e "      - Android Build Support (includes Android SDK + NDK Tools)"
echo -e "      - Windows Build Support (IL2CPP)"
echo -e "      - WebGL Build Support"
echo -e "    Other tools: Git for Windows, PowerShell 5.1+"
echo -e "    Agent type : Permanent agent, JNLP launch method"
echo -e "    Node labels: unity  windows"
echo ""

echo -e "${YELLOW}  Optional Linux Docker agent (Jenkins node label: 'unity-linux'):${NC}"
echo -e "    Platform   : Linux host with Docker 24+"
echo -e "    Image      : docker compose build (run in docker/ directory)"
echo -e "    License    : mount ./unity-license/Unity_lic.ulf at runtime"
echo -e "    Suitable for: Android, WebGL builds"
echo -e "    NOT suitable for: Windows .exe builds"
echo ""

# =============================================================================
# Step 5: Artifact location summary
# =============================================================================
echo -e "${BOLD}Step 5: Expected Artifact Locations (after a successful build)${NC}"
echo ""
echo -e "  Android APK  :  Builds/Android/${PROJECT_NAME}.apk"
echo -e "  Windows ZIP  :  artifacts/Windows_<git-sha>.zip"
echo -e "  WebGL ZIP    :  artifacts/WebGL_<git-sha>.zip"
echo -e "  Test results :  editmode-results.xml  playmode-results.xml"
echo -e "  Unity logs   :  unity_*.log  (archived on every run)"
echo ""

# =============================================================================
# Done
# =============================================================================
echo -e "${GREEN}${BOLD}Setup complete!${NC}"
echo ""
echo -e "Next steps:"
echo -e "  1. Commit this boilerplate to your Git repository."
echo -e "  2. Copy Assets/Editor/BuildScript.cs into your Unity project."
echo -e "  3. In Unity: File > Build Settings — add all scenes you want built."
echo -e "  4. Configure Jenkins credentials (see Step 3 above)."
echo -e "  5. In Jenkins: New Item > Pipeline."
echo -e "     - Pipeline definition: Pipeline script from SCM"
echo -e "     - Script path: Jenkinsfile"
echo -e "  6. Connect your Windows Unity agent with label 'unity'."
echo -e "  7. Trigger a build — choose BUILD_TARGET and enjoy!"
echo ""
