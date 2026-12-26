# SPDX-License-Identifier: AGPL-3.0-or-later
{
  description = "notatree-guo (ds-shard/dss-client) — Godot 4.7.2 Mono + .NET 10 dev shell";

  inputs = {
    nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";
  };

  outputs = { self, nixpkgs }:
    let
      systems = [ "x86_64-linux" "aarch64-linux" ];
      forAllSystems = f: nixpkgs.lib.genAttrs systems (system: f nixpkgs.legacyPackages.${system});
    in
    {
      devShells = forAllSystems (pkgs:
        let
          dotnet-combined = pkgs.dotnetCorePackages.combinePackages [
            pkgs.dotnetCorePackages.sdk_10_0
            pkgs.dotnetCorePackages.runtime_9_0
            pkgs.dotnetCorePackages.runtime_8_0
          ];

          pythonEnv = pkgs.python313.withPackages (ps: with ps; [
            pytest
            pytest-xdist
            pillow
            numpy
            scipy
            cryptography
            jsonschema
            pefile
            psutil
          ]);

          # Runtime shared libraries required by the upstream Godot 4.7.2 Mono binary and .NET
          runtimeLibs = with pkgs; [
            # .NET / native runtime
            stdenv.cc.cc.lib
            zlib
            icu
            openssl
            # Desktop / input / accessibility
            dbus
            udev
            fontconfig
            speechd-minimal
            # Audio (PipeWire / PulseAudio / ALSA)
            pipewire
            libpulseaudio
            alsa-lib
            # Graphics (OpenGL / EGL / Vulkan / DRM / GBM)
            libglvnd
            vulkan-loader
            libdrm
            libgbm
            # Wayland + X11 (XWayland / xvfb-run)
            wayland
            libxkbcommon
            libdecor
            libx11
            libxcb
            libxcursor
            libxext
            libxfixes
            libxi
            libxinerama
            libxrandr
            libxrender
            libxscrnsaver
          ];

          runtimeLibPath = pkgs.lib.makeLibraryPath runtimeLibs;

          devTools = with pkgs; [
            dotnet-combined
            pythonEnv
            nodejs_22
            nushell
            git
            git-lfs
            gh
            jq
            curl
            unzip
            xvfb-run
            patchelf
            ffmpeg-headless
            shellcheck
            pkg-config
            omnisharp-roslyn
            netcoredbg
          ];

          androidTools = with pkgs; [
            jdk17_headless
            android-tools
          ];

          dotnetEnv = {
            DOTNET_ROOT = "${dotnet-combined}/share/dotnet";
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
            DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1";
            DOTNET_NOLOGO = "1";
            NUGET_XMLDOC_MODE = "skip";
          };

          nuLaunchSnippet = ''
            nu_bin=""
            for candidate in \
              "/etc/profiles/per-user/''${USER:-}/bin/nu" \
              "/run/current-system/sw/bin/nu" \
              "$(command -v nu 2>/dev/null || true)" \
              "${pkgs.nushell}/bin/nu"; do
              if [ -n "$candidate" ] && [ -x "$candidate" ]; then
                nu_bin="$candidate"
                break
              fi
            done
            export _GUO_DEVSHELL_PATH="$PATH"
            export SHELL="$nu_bin"
            exec "$nu_bin" -e '
              if "_GUO_DEVSHELL_PATH" in $env {
                $env.PATH = (($env._GUO_DEVSHELL_PATH | split row (char esep)) | append $env.PATH | uniq)
                hide-env _GUO_DEVSHELL_PATH
              }
            '
          '';

          mkShellHook = { label, extraBanner ? "" }: ''
            export PATH="$DOTNET_ROOT:$PATH"
            export LD_LIBRARY_PATH="${runtimeLibPath}''${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
            if [ -d /run/opengl-driver/lib ]; then
              export LD_LIBRARY_PATH="$LD_LIBRARY_PATH:/run/opengl-driver/lib"
            fi

            if [[ $- == *i* ]] && [ -t 0 ] && [ -z "''${DIRENV_IN_ENVRC:-}" ]; then
              echo "${label} ready:"
              echo "  dotnet: $(dotnet --version)"
              echo "  python: $(python3 --version)"
              echo "  node:   $(node --version)"
              ${extraBanner}
              if [ ! -f sources/ClassicUO/external/cuoapi/cuoapi.dll ]; then
                echo "  hint: ClassicUO missing -> run launchers/pipeline/00_bootstrap.sh"
              fi
              godot_found=0
              for _g in tools/godot/Godot_v*; do
                if [ -e "$_g" ]; then
                  godot_found=1
                  break
                fi
              done
              if [ "$godot_found" -eq 0 ]; then
                echo "  hint: Godot missing -> run launchers/dev/fetch_godot.sh"
              fi
              unset godot_found _g
              if [ ! -f launchers/_shared/config.local.sh ]; then
                echo "  hint: config.local.sh missing -> cp launchers/_shared/config.local.sh.example launchers/_shared/config.local.sh"
              fi
              if [ -z "''${NO_NUSHELL:-}" ]; then
                ${nuLaunchSnippet}
              fi
            fi
          '';
        in
        {
          # Default dev shell (works with nix-ld, direnv, and launches Nushell interactively)
          default = pkgs.mkShell (dotnetEnv // {
            packages = devTools;
            shellHook = mkShellHook {
              label = "notatree-guo devShell";
            };
          });

          # Android export dev shell (adds JDK 17 and android-tools / adb)
          android = pkgs.mkShell (dotnetEnv // {
            packages = devTools ++ androidTools;
            JAVA_HOME = "${pkgs.jdk17_headless}";
            UO_ANDROID_JDK = "${pkgs.jdk17_headless}";
            shellHook = mkShellHook {
              label = "notatree-guo Android devShell";
              extraBanner = ''echo "  java:   $(java -version 2>&1 | head -n 1)"'';
            };
          });

          # FHS alternative in case the upstream Godot binary fails without nix-ld
          fhs = (pkgs.buildFHSEnv {
            name = "notatree-guo-fhs";
            targetPkgs = _: devTools ++ runtimeLibs;
            profile = ''
              export DOTNET_ROOT="${dotnet-combined}/share/dotnet"
              export DOTNET_CLI_TELEMETRY_OPTOUT="1"
              export DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1"
              export DOTNET_NOLOGO="1"
              export NUGET_XMLDOC_MODE="skip"
              export PATH="$DOTNET_ROOT:$PATH"
            '';
            runScript = pkgs.writeShellScript "notatree-guo-fhs-shell" ''
              if [ -z "''${NO_NUSHELL:-}" ] && [ -t 0 ] && [ "$#" -eq 0 ]; then
                ${nuLaunchSnippet}
              fi
              exec bash "$@"
            '';
          }).env;
        }
      );
    };
}
