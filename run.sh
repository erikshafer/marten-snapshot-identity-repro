#!/usr/bin/env bash
# Runs the JasperFx/marten#6275 repro: the minimal program, then the variant matrix, once per Marten version.
#
#   ./run.sh                                   the Marten version in Directory.Build.props
#   ./run.sh --marten 10.0.1,10.0.0,9.64.0     several versions from nuget.org
#   ./run.sh --marten-source ~/src/marten      pack a Marten checkout and run against it
#   ./run.sh --trace A H L                     only these variants, with full stack traces
#
# Options: --marten V[,V...]  --marten-source PATH  --trace  --expect-fixed  --no-docker  --save
# Starts PostgreSQL with docker compose unless --no-docker is given or REPRO_PG is set.
# Exits 0 when every variant behaves as the issue reports (or, with --expect-fixed, when every variant passes).
set -uo pipefail
cd "$(dirname "$0")"

versions=""
source_dir=""
save=0
no_docker=0
variant_args=()

while [[ $# -gt 0 ]]; do
  case "$1" in
    --marten) versions="$2"; shift 2 ;;
    --marten-source) source_dir="$2"; shift 2 ;;
    --trace|--expect-fixed) variant_args+=("$1"); shift ;;
    --no-docker) no_docker=1; shift ;;
    --save) save=1; shift ;;
    -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
    *) variant_args+=("$1"); shift ;;
  esac
done

step() { printf '\n==> %s\n' "$1"; }

if [[ -z "$versions" ]]; then
  versions="$(sed -n 's:.*<MartenVersion[^>]*>\(.*\)</MartenVersion>.*:\1:p' Directory.Build.props | head -n 1)"
fi

# PostgreSQL
if [[ $no_docker -eq 1 || -n "${REPRO_PG:-}" ]]; then
  step "Using PostgreSQL from REPRO_PG, or none (--no-docker)"
elif command -v docker >/dev/null 2>&1; then
  step "Starting PostgreSQL 19 (docker compose)"
  docker compose up -d --wait || echo "warning: docker compose failed. Failing variants still fail; passing variants need PostgreSQL." >&2
else
  echo "warning: docker not found. Failing variants still fail; passing variants need PostgreSQL (set REPRO_PG)." >&2
fi

# Marten from source
if [[ -n "$source_dir" ]]; then
  project="$source_dir/src/Marten/Marten.csproj"
  [[ -f "$project" ]] || { echo "No Marten project at $project" >&2; exit 2; }
  local_version="99.0.0-local.$(date -u +%Y%m%d%H%M%S)"
  step "Packing $project as Marten $local_version"
  dotnet pack "$project" -c Release -o "$PWD/local-packages" -p:Version="$local_version" -nologo -v q || exit 2
  versions="$local_version"
fi

case "$(uname -s)" in
  Linux*) os=linux ;;
  Darwin*) os=macos ;;
  *) os=windows ;;
esac

exit_code=0
IFS=',' read -r -a version_list <<< "$versions"
for version in "${version_list[@]}"; do
  log=/dev/null
  if [[ $save -eq 1 ]]; then
    mkdir -p results
    log="results/marten-$version-$os.txt"
    : > "$log"
  fi

  step "Building with Marten $version"
  for p in src/Minimal src/Variants; do
    if ! build_output="$(dotnet build "$p" -c Release -p:MartenVersion="$version" -nologo -v q 2>&1)"; then
      echo "$build_output"; echo "Build of $p failed for Marten $version" >&2; exit 2
    fi
  done

  step "Minimal (Marten $version): expected to throw ArgumentNullException at Snapshot<T>()"
  echo "==> Minimal (Marten $version)" >> "$log"
  dotnet run --project src/Minimal -c Release --no-build -p:MartenVersion="$version" 2>&1 | tee -a "$log"
  minimal_exit=${PIPESTATUS[0]}
  if [[ $minimal_exit -ne 0 ]]; then echo "(minimal exited with code $minimal_exit)"; else echo "(minimal completed: the bug did not reproduce)"; fi

  step "Variants (Marten $version)"
  printf '\n==> Variants (Marten %s)\n' "$version" >> "$log"
  dotnet run --project src/Variants -c Release --no-build -p:MartenVersion="$version" -- ${variant_args[@]+"${variant_args[@]}"} 2>&1 | tee -a "$log"
  [[ ${PIPESTATUS[0]} -eq 0 ]] || exit_code=1
done

exit $exit_code
