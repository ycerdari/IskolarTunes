# Artist verification

Apply `20261218080000_AddArtistVerification` before serving this version. Existing approved profiles keep their access and badge state. Pending profiles from older versions, transfers or role grants can add their evidence under **Artist application status**. They can save drafts while waiting.

## Review process

- Artist registration, external artist sign-up, listener applications and resubmissions require an HTTPS music link, a 20–500 character contribution and a rights declaration. Submission time records the declaration. The app never fetches the URL. Reviewers should check the destination before opening the external link and avoid downloads or login prompts.
- Reviewers use **Admin → Artist applications**. Approval requires a confirmed account email and explicit acknowledgement of the sample review. A confirmed `@pup.edu.ph` address is a separate signal. Applicants may use another email. The artist badge records manual music review and makes no claim about enrollment.
- Declines require a reason visible on the application page and in Studio notifications. The artist can revise the application in place. Each submission has a fresh identifier so old review forms cannot approve it. A decision, its audit record and the notification commit together. Private approval notes stay in the audit log.
- Current evidence is stored on the artist profile and replaced on resubmission. Administrative decision history remains in the audit log. Do not solicit IDs, credentials or confidential documents. The migration blocks rollback when it would discard submitted evidence or review data, or leave incompatible role states. Back up before upgrading.

The named filters use [PUP’s undergraduate program list](https://www.pup.edu.ph/Academic/Undergrad). Other and None remain available during registration. They do not earn college stamps.

## Automated checks

The branch workflow uses disposable SQL Server databases and a loopback-only site. After testing that unconfirmed registration blocks access, the fixture marks only its new synthetic artist email confirmed. It then checks two independent sessions through rejection, resubmission, stale review, approval, audit privacy and Studio access. Live SMTP and external provider sign-in require separate environment checks.
