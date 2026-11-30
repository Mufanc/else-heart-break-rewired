set positional-arguments

# Build the standalone macOS ARM64 app.
build output="":
    @zsh ./build-arm64.zsh "$1"

# Regenerate the game DLLs from the checked-in original baseline.
rebuild-dlls:
    @zsh ./managed-tools/rebuild.zsh
