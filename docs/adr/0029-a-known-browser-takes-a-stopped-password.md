# A browser where the person signed in before takes a stopped password

The 100th wrong password in a row for one account stops password sign-in for that account ([ADR 0024](0024-recall-signs-people-in-with-its-own-passwords.md)). Since `TrustedProxies`, the Server sees the address of each client behind a proxy, so each client has its own wait: 5 free tries, then a wait that doubles from 30 seconds to 15 minutes. A stranger at one address then needs about 23 hours of tries to stop an account, and a stranger with many addresses, such as an IPv6 `/48` or many hosts, needs minutes. A stopped person cannot sign in until an Admin issues a temporary password, and an Owner with no other Admin needs the `claim-owner` file on the disk. So the stop alone lets a stranger lock out each person of the household.

So the stop stays for each browser that Recall does not know, and a browser where the person signed in with a password since the last change of that password still takes the password. A right password on it ends the stop. [PWD-24](../specs/password-login.md) gives the rule.

## Considered options

- **Remove the stop, and keep only the wait of each pair.** We did not choose this option. A stranger with many addresses then gets tries with no limit against one account. NIST SP 800-63B-4 keeps a limit of 100 failed tries in a row on one account.
- **A wait for each account, with no stop.** We did not choose this option. A script that tries each time the wait ends keeps the wait on, so the person never gets a turn.
- **Keep the stop with no other way out than an Admin.** This was the behavior before this decision. We did not choose this option, because a stranger can lock out each person, and the Owner, at will.
- **A browser where the person signed in before takes a stopped password.** We chose this option. NIST SP 800-63B-4 keeps the limit of 100 and names a list of the places where the subscriber signed in before as a way to keep a stranger from locking the subscriber out. The "device cookie" of OWASP is the form of that list for a browser.

## Consequences

- Each password sign-in that starts a session or an app code writes a cookie, `__Host-recall_known_browser` on https and `recall_known_browser` on http, for 400 days from the last write. It holds a random browser ID and, for each of the last 5 people who signed in on that browser, the user ID and the time of the last change of the password. Data Protection protects it under its own purpose. [Cookies](../authentication.md#cookies) gives its attributes.
- A new temporary password, a choice, a change, and the owner claim each move the time of the last change, so each makes a browser unknown for that person. The browser that makes a change writes its new entry, so a person who changes the password keeps that browser as a way back. A stranger who gets the cookie loses it at the next new password.
- A try on a stopped password from a known browser waits for the pair of the login name and the browser ID, as well as the pair of the login name and the address. So a person who holds a copied cookie and moves to a new address for each try still waits. A copied cookie gives no session.
- A sign-out keeps the cookie, so a browser that a household shares stays known for each person who signed in on it. To make a browser forget, clear the cookies of the site.
- A native app signs in on the Server page in the system browser. The iOS app asks for an ephemeral browser session, which keeps no cookie, so the app is never a known browser. A stopped person ends the stop on a known web browser, and then the app signs in.
- A new device, a browser that cleared its cookies, and a value that does not unprotect, such as after a loss of the Data Protection keys, get the stop as before. The way out is a temporary password from an Admin, or the owner claim.
- A password change does not read the cookie, so a stopped password refuses each change. The person signs in on a known browser first, which ends the stop.
- While password login is Off, a stopped password answers as a login name that no credential holds on each browser, as before.
- The last-Admin rule of PWD-22 still counts a stopped password as one that cannot sign in.
