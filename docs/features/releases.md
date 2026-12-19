# Releases

## Versioning

- Semantic versioning, cut by release-please from conventional commits on `main`: `fix` raises the patch, `feat` the
  minor, a breaking change (`!` or a `BREAKING CHANGE` footer) the major.
- The release and its image come from one run of `release-please.yml`: the `image` job, gated on `release_created`,
  pushes `X.Y.Z`, `X.Y` and `latest` for linux/amd64 and linux/arm64. Release-please writes through a GitHub App
  token, so its release PR runs the required checks.
- `README.md` and `site/index.html` are `extra-files` of release-please: their image lines carry the
  `x-release-please-version` marker, and the Aspire blocks carry the tag too.

## Preview image

- `preview-image.yml` pushes every code change on `main` as `preview` (moving) and `preview-<short sha>` (pinned),
  for linux/amd64 and linux/arm64. A change of only `*.md` files, `docs/`, `site/` and `examples/` builds nothing.
- `latest` and the version tags come only from a release. A preview has no version of its own: release-please
  picks the next one when the release PR merges, so the app in a preview image still reports the last release.
- The merge of a release PR builds a preview too, so `preview` is never older than `latest`.
- It does not wait for `build-and-test` on `main`: the required checks of the pull request already ran.
- Weekly, `preview-prune` (`scripts/prune-preview-images.sh`) deletes pinned previews past the newest 10, with
  their platform and attestation manifests. It never deletes a version that carries another tag.

| Release | Date | Contents |
|---|---|---|
| 1.0.0 | 2026-12-02 | First release: lists, explorer, send, re-send, purge, entity properties, read-only mode, health, image. Release-please starts at 1.0.0, so there was never a 0.x |
| 1.1.0 | 2026-12-03 | MCP server; navigation bar, URLs, settings and copy; the re-send message ID fix; default port 8080 → 8390 (breaking by the rule below, accepted in a minor release because the project had no other users yet) |
| 1.2.0 | 2026-12-12 | Dead-letter action and `dead_letter_message`; Receive mode; the project page |
| 1.2.1 | 2026-12-13 | No change to the app (CI and the Aspire guide) |

## Breaking changes

A major release is needed for:

- renaming or removing a setting or environment variable;
- changing a default so that an existing compose file behaves differently;
- changing the port or a health endpoint path;
- renaming or removing an MCP tool, one of its parameters or result fields.

## Project page

- <https://wondertalik.github.io/servicebus-emulator-explorer/>, from `site/index.html` and `site/style.css`, deployed
  by `pages.yml` on pushes to `main` that touch it. The artifact is assembled from `site/`, `docs/images/` and the
  app's `favicon.svg` (`scripts/assemble-site.sh`; `scripts/preview-site.sh` previews it).
- Content: logo, name, tagline, buttons; the message-detail screenshot; a feature list with screenshots; the quick
  start; the MCP server; the security note; a footer with "Not affiliated with or endorsed by Microsoft."
- Light and dark by `prefers-color-scheme`, dark screenshots through `<picture>`; usable at phone width and by
  keyboard; no analytics, trackers, external fonts or CDNs; the only script is the copy button.
- Its quick start, MCP and Aspire blocks mirror the README's compose snippet, `docs/mcp-server.md` and
  `docs/aspire.md`: change them together.
- Screenshots in `docs/images/`: light and a `-dark.png` copy, 1440x900, sample entities and invented data only.
