# Readarr (cryd-s fork)

This is a community fork of [Readarr](https://github.com/Readarr/Readarr), the ebook and audiobook collection manager. The original project was retired in June 2025 (see the announcement below) because its metadata server stopped working. This fork is not affiliated with or supported by the Readarr or Servarr team.

What this fork changes:

- **Metadata works again.** Books and authors come directly from [Open Library](https://openlibrary.org) (the default, no account needed) or from [Hardcover](https://hardcover.app) (needs your own free API token, entered under Settings > Metadata). The old Goodreads based server can still be selected.
- **Existing libraries can move.** Settings > Metadata lists the authors that still carry Goodreads ids, looks them up in the new source and shows what it found before anything changes. Moving them keeps files, history and monitoring; a backup is made first.
- **Import lists follow the metadata source.** Items from Goodreads lists are looked up in the configured source instead of being added with Goodreads ids. There is also an import list for the reading statuses and lists of a Hardcover account.
- **Language aware.** Searches prefer editions in the language of the library, and releases marked with another language than the wanted edition are rejected (Settings > Indexers > Options).
- **A handful of fixes** that were waiting upstream: multi-format releases, `{{` and `}}` in naming formats, `.opus` audio files, large author images in the add dialog, filenames limited to 255 characters.
- **Books the metadata source does not list.** With "Add Books the Metadata Source Does Not List" switched on under Settings → Media Management, a library scan adds files that match no book as a book of their own, with the author and the title the file names. Off by default. These entries have no metadata to refresh; downloads are not affected.
- **Magazines.** Search for the name under Add New and pick the entry marked "Magazine". New issues are then looked for on the indexers every six hours and downloaded as they appear, each as its own entry ("Men's Health UK 2027-01"). Issues from the year before the magazine was added are listed without being downloaded; they can be fetched with the search of the single issue.
- **Calibre-Web Automated** as a connection.
- **No error reports are sent** to the Servarr team's servers.

Known limits:

- Authors that are not moved keep their Goodreads ids and keep using the old server, which only answers for what it has cached.
- When moving, a book the new source does not list, or that the metadata profile filters out, is not carried over. The preview names these books. Those with files stay in the library as they are.
- Magazines are found by the names of the releases, which no metadata source checks. Every regional edition an indexer offers under the name counts as its own issue ("Men's Health UK", "Men's Health USA"). To get one of them only, add the magazine under the longer name ("Men's Health UK") or use a release profile with required words. Newznab and Torznab indexers are searched in category 7010 as well; the RSS feed only brings magazines when that category is selected on the indexer.
- The Hardcover source and the Hardcover import list are new and have seen little real-world use. Please report problems.

## Docker

```
docker run -d --name readarr \
  -p 8787:8787 \
  -e PUID=99 -e PGID=100 -e UMASK=022 -e TZ=Europe/Berlin \
  -v /path/to/appdata:/config \
  -v /path/to/data:/data \
  ghcr.io/cryd-s/readarr:latest
```

On Unraid, install it from the Apps tab. Problems and wishes go to the [issues](https://github.com/cryd-s/Readarr/issues) of this repository, not to the original project.

---

# Announcement: Retirement of Readarr

We would like to announce that the [Readarr project](<https://github.com/Readarr/Readarr>) has been retired. This difficult decision was made due to a combination of factors: the project's metadata has become unusable, we no longer have the time to remake or repair it, and the community effort to transition to using Open Library as the source has stalled without much progress.

Third-party metadata mirrors exist, but as we're not involved with them at all, we cannot provide support for them. Use of them is entirely at your own risk. The most popular mirror appears to be [rreading-glasses](<https://github.com/blampe/rreading-glasses>).

Without anyone to take over Readarr development, we expect it to wither away, so we still encourage you to seek alternatives to Readarr.

## Key Points:
- **Effective Immediately**: The retirement takes effect immediately. Please stay tuned for any possible further communications.
- **Support Window**: We will provide support during a brief transition period to help with troubleshooting non metadata related issues.
- **Alternative Solutions**: Users are encouraged to explore and adopt any other possible solutions as alternatives to Readarr.
- **Opportunities for Revival**: We are open to someone taking over and revitalizing the project. If you are interested, please get in touch.
- **Gratitude**: We extend our deepest gratitude to all the contributors and community members who supported Readarr over the years.

Thank you for being part of the Readarr journey. For any inquiries or assistance during this transition, please contact our team.

Sincerely,  
The Servarr Team

# Readarr

[![Build Status](https://dev.azure.com/Readarr/Readarr/_apis/build/status/Readarr.Readarr?branchName=develop)](https://dev.azure.com/Readarr/Readarr/_build/latest?definitionId=1&branchName=develop)
[![Translated](https://translate.servarr.com/widgets/servarr/-/readarr/svg-badge.svg)](https://translate.servarr.com/engage/readarr/?utm_source=widget)
[![Docker Pulls](https://img.shields.io/docker/pulls/hotio/readarr)](https://wiki.servarr.com/readarr/installation#docker)
[![Donors on Open Collective](https://opencollective.com/Readarr/backers/badge.svg)](#backers)
[![Sponsors on Open Collective](https://opencollective.com/Readarr/sponsors/badge.svg)](#sponsors)
[![Mega Sponsors on Open Collective](https://opencollective.com/Readarr/megasponsors/badge.svg)](#mega-sponsors)

### Readarr is currently in beta testing and is generally still in a work in progress. Features may be broken, incomplete, or cause spontaneous combustion

Readarr is an ebook and audiobook collection manager for Usenet and BitTorrent users. It can monitor multiple RSS feeds for new books from your favorite authors and will grab, sort, and rename them.
Note that only one type of a given book is supported. If you want both an audiobook and ebook of a given book you will need multiple instances.

## Major Features Include

* Can watch for better quality of the ebooks and audiobooks you have and do an automatic upgrade. *e.g. from PDF to AZW3*
* Support for major platforms: Windows, Linux, macOS, Raspberry Pi, etc.
* Automatically detects new books
* Can scan your existing library and download any missing books
* Automatic failed download handling will try another release if one fails
* Manual search so you can pick any release or to see why a release was not downloaded automatically
* Advanced customization for profiles, such that Readarr will always download the copy you want
* Fully configurable book renaming
* SABnzbd, NZBGet, QBittorrent, Deluge, rTorrent, Transmission, uTorrent, and other download clients are supported and integrated
* Full integration with Calibre (add to library, conversion) (Requires Calibre Content Server)
* And a beautiful UI

## Support

[![Wiki](https://img.shields.io/badge/servarr-wiki-181717.svg?maxAge=60)](https://wiki.servarr.com/readarr)
[![Discord](https://img.shields.io/badge/discord-chat-7289DA.svg?maxAge=60)](https://readarr.com/discord)

Note: GitHub Issues are for Bugs and Feature Requests Only

[![GitHub - Bugs and Feature Requests Only](https://img.shields.io/badge/github-issues-red.svg?maxAge=60)](https://github.com/Readarr/Readarr/issues)

## Contributors & Developers

[API Documentation](https://readarr.com/docs/api/)

This project exists thanks to all the people who contribute.
- [Contribute (GitHub)](CONTRIBUTING.md)
- [Contribution (Wiki Article)](https://wiki.servarr.com/readarr/contributing)

[![Contributors List](https://opencollective.com/Readarr/contributors.svg?width=890&button=false)](https://github.com/Readarr/Readarr/graphs/contributors)

## Backers

Thank you to all our backers! 🙏 [Become a backer](https://opencollective.com/Readarr#backer)

[![Backers List](https://opencollective.com/Readarr/backers.svg?width=890)](https://opencollective.com/Readarr#backer)

## Sponsors

Support this project by becoming a sponsor. Your logo will show up here with a link to your website. [Become a sponsor](https://opencollective.com/readarr#sponsor)

[![Sponsors List](https://opencollective.com/Readarr/sponsors.svg?width=890)](https://opencollective.com/readarr#sponsor)

## Mega Sponsors

[![Mega Sponsors List](https://opencollective.com/Readarr/tiers/mega-sponsor.svg?width=890)](https://opencollective.com/readarr#mega-sponsor)

## DigitalOcean

This project is also supported by DigitalOcean
<p>
  <a href="https://www.digitalocean.com/">
    <img src="https://opensource.nyc3.cdn.digitaloceanspaces.com/attribution/assets/SVG/DO_Logo_horizontal_blue.svg" width="201px">
  </a>
</p>

### License

* [GNU GPL v3](http://www.gnu.org/licenses/gpl.html)
* Copyright 2010-2022
