#!/usr/bin/env bash
set -euo pipefail

# Build script for the BackInStock Processor Docker image.
#
# This script is intentionally minimal and CI-friendly. It:
#   - Uses sensible defaults for image name, tag, Dockerfile and context.
#   - Can be customized via environment variables:
#       IMAGE_NAME    - Docker image name (default: back-in-stock-processor)
#       IMAGE_TAG     - Docker image tag  (default: latest)
#       DOCKERFILE    - Path to Dockerfile (default: <repo-root>/Dockerfile.processor)
#       BUILD_CONTEXT - Docker build context (default: <repo-root>)
#   - Fails fast with clear error messages when prerequisites are missing.
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# Assume this script lives in <repo-root>/scripts
REPO_ROOT="${SCRIPT_DIR%/scripts}"
IMAGE_NAME="${IMAGE_NAME:-back-in-stock-processor}"
IMAGE_TAG="${IMAGE_TAG:-latest}"
DOCKERFILE_DEFAULT="${REPO_ROOT}/Dockerfile.processor"
DOCKERFILE="${DOCKERFILE:-${DOCKERFILE_DEFAULT}}"
BUILD_CONTEXT="${BUILD_CONTEXT:-${REPO_ROOT}}"
usage() {
  cat <<EOF
Usage: $(basename "$0") [--help]
Builds the BackInStock Processor Docker image.
Environment variables:
  IMAGE_NAME    Docker image name (default: ${IMAGE_NAME})
  IMAGE_TAG     Docker image tag  (default: ${IMAGE_TAG})
  DOCKERFILE    Path to Dockerfile (default: ${DOCKERFILE_DEFAULT})
  BUILD_CONTEXT Docker build context directory (default: ${BUILD_CONTEXT})
Examples:
  IMAGE_TAG=prod $(basename "$0")
  IMAGE_NAME=my-registry/backinstock-processor IMAGE_TAG=1.0.0 $(basename "$0")
EOF
}
if [[ "${1:-}" == "-h" || "${1:-}" == "--help" ]]; then
  usage
  exit 0
fi
if ! command -v docker >/dev/null 2>&1; then
  echo "Error: 'docker' command not found. Please install Docker and try again." >&2
  exit 1
fi
if [[ ! -f "${DOCKERFILE}" ]]; then
  echo "Error: Dockerfile '${DOCKERFILE}' not found." >&2
  echo "You can override the path with the DOCKERFILE environment variable." >&2
  exit 1
fi
echo "Building BackInStock Processor image:"
echo "  Image name   : ${IMAGE_NAME}"
echo "  Image tag    : ${IMAGE_TAG}"
echo "  Dockerfile   : ${DOCKERFILE}"
echo "  Build context: ${BUILD_CONTEXT}"
docker build \
  -f "${DOCKERFILE}" \
  -t "${IMAGE_NAME}:${IMAGE_TAG}" \
  "${BUILD_CONTEXT}"
echo "Successfully built image '${IMAGE_NAME}:${IMAGE_TAG}'."
