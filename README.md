# CloudBox

CloudBox is a web app for sharing documents and photos with named users. Each file has an owner and a revision history. Restoring an earlier version creates a new revision, so collaborators can still retrieve the drafts in between.

Viewers can download any version. Editors can also upload revisions. Owners manage access, move files and recover deleted items. Folder permissions apply to everything inside the folder. The sharing window shows where each person’s access comes from.

## Architecture

ASP.NET Core 10 serves the browser client and API. Identity handles email verification, password recovery and optional two-factor authentication. The activity log records sign-ins and file operations in UTC. The browser displays dates in local time.

The Azure deployment runs on a single Linux App Service instance. SQLite stores accounts, permissions and revision metadata. File contents live in a private directory on persistent storage. Azure Communication Services sends account emails.

## Project materials

- [Final report](FinalReport.pdf)
- [Technical documentation](docs/final/CloudBox-Project-Documentation.pdf)
- [Presentations](presentations/)
