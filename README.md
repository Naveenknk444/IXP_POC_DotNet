# IXP POC

A personal proof of concept that copies the real SLS flow: a PDF goes into an input folder, UiPath IXP extracts the data, and a JSON file comes back into an output folder.

Fake documents only, personal UiPath account, personal laptop.

## Contents

1. [Goal](#1-goal)
2. [UiPath account setup](#2-uipath-account-setup)
3. [Test documents](#3-test-documents)
4. [IXP project](#4-ixp-project)
5. [Validate and publish](#5-validate-and-publish)
6. [App login (External application)](#6-app-login-external-application)
7. [Local folders](#7-local-folders)
8. [.NET project](#8-net-project)
9. [How the app works](#9-how-the-app-works)
10. [Reading the result JSON](#10-reading-the-result-json)
11. [Problems hit and fixes](#11-problems-hit-and-fixes)
12. [Current status](#12-current-status)
13. [Possible next steps](#13-possible-next-steps)

## 1. Goal

- Drop a PDF into an input folder (stands in for the SFTP input folder).
- A .NET console app picks it up and sends it to UiPath IXP, up to 3 files at a time.
- IXP extracts 50 fields from a promissory note.
- The app saves the JSON to an output folder and moves the PDF to `processed` or `failed`.

## 2. UiPath account setup

1. Signed up at cloud.uipath.com with a personal email. Plan: Community.
2. Organization: `ravanlab`. Tenant: `DefaultTenant`.
3. IXP was not enabled by default. Fixed it in **Admin → DefaultTenant → Services → + Add services → IXP**.

## 3. Test documents

- Generated 30 fake promissory notes (2 pages each, same layout, 50 fields, fictitious lender "Desert Sun Capital Bank, N.A.").
- Also created `ground_truth.csv` / `ground_truth.json` with the correct value of every field for every file, to check IXP's answers.
- Saved everything in the Google Drive folder "IXP POC - Promissory Notes".
- Notes 01–03 (or up to 10) are for training; 11–30 are kept for testing, since IXP has never seen them.

## 4. IXP project

1. **IXP → Unstructured and complex documents → Create project**.
2. First project ("Promissory Notes POC"): taxonomy import kept failing with `Cannot read properties of undefined (reading 'field_type_id')`.
3. Created a second, empty project: **Promissory Notes Autopilot**. Autopilot did not generate fields, but importing `promissory_note_taxonomy.json` into this empty project worked — all 50 fields loaded.
4. Uploaded 3 sample notes (the trial allows up to 5 sample documents per project).

> **Lesson:** the taxonomy import worked only on a brand-new, empty project.

## 5. Validate and publish

1. **Build → Validate predictions**: IXP showed its extracted values next to each PDF.
2. Checked key fields (note number, principal, borrower name), then **Submit annotations → Confirm** for all 3 documents.
3. Project score: 100 (based on only 3 documents).
4. **Publish** tab → published the version with tag `Live`.
5. Model used under the hood: Gemini 2.5 Flash (shown in the project export as `model_version: gemini_2_5_flash`).

## 6. App login (External application)

1. **Admin → External applications → Add application**.
2. Name: `IXP_POC`. Type: Confidential application.
3. Scopes: resource Document Understanding, application scopes starting with `Du` (Digitization and Extraction are the ones really needed).
4. Redirect URL: not needed (only for browser logins).
5. Token lifetime: default 3600 seconds (1 hour).
6. Saved the App ID and App Secret locally. The secret is shown only once.

> **Security note:** never paste the secret into chats or code. If it leaks, generate a new one in External applications.

## 7. Local folders

| Folder | Purpose |
|---|---|
| `C:\IXP_POC\input` | Drop PDFs here (acts like SFTP) |
| `C:\IXP_POC\output` | JSON results |
| `C:\IXP_POC\processed` | PDFs that succeeded |
| `C:\IXP_POC\failed` | PDFs that failed |

## 8. .NET project

1. Stayed on .NET 9 (already installed). .NET 11 is the latest, but not required for this POC.
2. Created the project from CMD:

   ```cmd
   dotnet new console -n IXP_POC_DotNet -f net9.0
   ```

3. Stored the credentials with user secrets (kept on the laptop only, never in Git):

   ```cmd
   dotnet user-secrets init
   dotnet user-secrets set "UiPath:ClientId" "<app id>"
   dotnet user-secrets set "UiPath:ClientSecret" "<app secret>"
   ```

4. Code layout (one solution, two console apps and a small shared library):

   ```text
   IXP_POC_DotNet.sln
   src/
     IXP_POC_DotNet/                  PDF → IXP → raw JSON
       Program.cs                     startup: token, find project, start watching
       appsettings.json
       Configuration/AppSettings.cs   settings from appsettings.json + user secrets
       UiPath/IxpClient.cs            all UiPath IXP API calls
       Processing/InputFolderWatcher.cs   input folder loop, parallel limit
       Processing/PdfProcessor.cs     one PDF: digitize, extract, save, move
     IXP_JsonFormatter/               raw JSON → small JSON (field, value, confidence)
       Program.cs                     watch loop
       appsettings.json               folder paths
       FormatterFolders.cs            folder paths read from appsettings.json
       JsonFileFormatter.cs           one file: format, save, archive
       ExtractionResultReader.cs      reads the Body fields from the raw JSON
     IXP_Shared/                      class library used by both apps
       FileReadiness.cs               "is this file finished copying" check
   ```

   Run either app from the repo root:

   ```cmd
   dotnet run --project src\IXP_POC_DotNet
   dotnet run --project src\IXP_JsonFormatter
   ```

## 9. How the app works

Base URL: `https://cloud.uipath.com/ravanlab/DefaultTenant/du_/api/framework`

1. **Get token:** sends App ID + Secret to UiPath, gets a token (valid 1 hour).
2. **Discover project:** calls the projects list and finds "Promissory Notes Autopilot". It returns the project ID, version 4 tagged `live`, and the extractor `gpt_ixp_4`.
3. **Digitize:** uploads the PDF to `/digitization/start`. Returns a `documentId`. IXP turns the PDF into text plus word positions.
4. **Wait:** checks `/digitization/result/{documentId}` every 3 seconds until `Succeeded`.
5. **Extract:** posts the `documentId` to `/extractors/gpt_ixp_4/extraction/start`. Returns a `resultUrl`.
6. **Wait:** checks the `resultUrl` every 3 seconds until `Succeeded`.
7. **Save:** writes the JSON to `output` with the same name as the PDF.
8. **Move:** PDF → `processed` on success, → `failed` on any error. A failure in one file does not stop the others.
9. **Watch mode:** the whole thing runs inside a loop that checks the input folder every 5 seconds, skipping files still being copied. Stop with Ctrl+C.
10. **Parallel processing:** each pass collects the ready PDFs and processes up to 3 at the same time (`Parallel.ForEachAsync`). Steps 3–8 run per file in `PdfProcessor.ProcessAsync`, sharing one `HttpClient` and one token. The limit comes from `Processing:MaxParallelFiles` in `appsettings.json` (default 3); restart the app after changing it.

Because several files run at once, their log lines are mixed together, so every line starts with the file name:

```text
[promissory_note_12_PN-2026-10444.pdf] Digitization: Succeeded
[promissory_note_13_PN-2026-10481.pdf] Extraction: Running
[promissory_note_12_PN-2026-10444.pdf] Saved: C:\IXP_POC\output\promissory_note_12_PN-2026-10444.json
```

## 10. Reading the result JSON

The result is laid out like a table with two rows:

- **Header row:** just the 50 field names. Confidence is -1 because these aren't answers.
- **Body row:** the real values.

Each field has:

| Property | Meaning |
|---|---|
| `Value` | What IXP found. Dates come back as ISO (e.g. `2026-10-13T00:00:00Z`); money as `1944000.00 USD`. |
| `Confidence` | How sure IXP is (0 to 1). |
| `OcrConfidence` | -1 means not measured, e.g. when IXP trimmed the text ("State of Arizona" → "Arizona"). |
| `Reference` | Page and box coordinates of where the value is on the PDF. This is why the file is so big. |

Example from note 11: almost every field was about 0.999, but `borrower_city` was 0.555. That is under the 95% threshold, so in the real flow it would go to review.

## 11. Problems hit and fixes

| Problem | Fix |
|---|---|
| IXP not visible after signup | Add IXP under **Admin → Tenant → Services** |
| Taxonomy import error (`field_type_id`) | Import into a brand-new empty project |
| Autopilot created 0 fields | Imported the taxonomy file instead |
| "Could not copy" build error | Close the old console window / Shift+F5, then rebuild |
| Only one PDF processed | Replaced `.First()` with a `foreach` loop |
| Usage showed 0% under **Licenses → Consumables** | Usage updates with a delay; console output is the real proof |

## 12. Current status

- End to end working: input → IXP → JSON in output → PDF moved to processed.
- Watch mode added so new files are picked up automatically.
- Parallel processing added (up to 3 files at a time). Not yet run end to end.

## 13. Possible next steps

- Shrink the JSON to just field name, value, and confidence (what SLS would actually use).
- Automatic token refresh, so the app can run longer than 1 hour.
- Flag fields under 95% confidence for review.
- Compare results against `ground_truth.csv`.
- Check bank policy before bringing any of this onto the office laptop.
