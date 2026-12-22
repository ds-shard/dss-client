{
  description = "Dev shell para Moshu Godot Ultima Online (.NET 10 + Godot 4.7.2 Mono)";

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
            pkgs.dotnetCorePackages.runtime_8_0
          ];

          # Bibliotecas de runtime exigidas pelo binário upstream do Godot Mono + .NET
          runtimeLibs = with pkgs; [
            stdenv.cc.cc.lib
            zlib
            icu
            openssl
            dbus
            udev
            fontconfig
            alsa-lib
            libpulseaudio
            # Gráficos (Vulkan / OpenGL)
            libGL
            vulkan-loader
            # Wayland e X11 (para XWayland e xvfb-run)
            wayland
            libxkbcommon
            xorg.libX11
            xorg.libXcursor
            xorg.libXext
            xorg.libXi
            xorg.libXinerama
            xorg.libXrandr
            xorg.libXrender
            xorg.libXfixes
          ];

          devTools = with pkgs; [
            dotnet-combined
            python312
            git
            curl
            unzip
            xvfb-run
            patchelf
          ];
        in
        {
          # Shell padrão (funciona bem com nix-ld e direnv)
          default = pkgs.mkShell {
            packages = devTools;

            DOTNET_ROOT = "${dotnet-combined}/share/dotnet";
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
            LD_LIBRARY_PATH = pkgs.lib.makeLibraryPath runtimeLibs;

            shellHook = ''
              export PATH="$DOTNET_ROOT:$PATH"
              echo "Moshu Godot UO devShell pronto!"
              echo "  dotnet: $(dotnet --version)"
              echo "  python: $(python3 --version)"
            '';
          };

          # Alternativa FHS caso o binário baixado pelo fetch_godot.sh falhe sem nix-ld
          fhs = (pkgs.buildFHSEnv {
            name = "moshu-godot-uo-fhs";
            targetPkgs = _: devTools ++ runtimeLibs;
            profile = ''
              export DOTNET_ROOT="${dotnet-combined}/share/dotnet"
              export DOTNET_CLI_TELEMETRY_OPTOUT="1"
              export PATH="$DOTNET_ROOT:$PATH"
            '';
          }).env;
        }
      );
    };
}
