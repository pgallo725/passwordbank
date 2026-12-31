using PasswordBank.Application;
using PasswordBank.Cryptography;
using PasswordBank.DataModel;
using PasswordBank.Foundation;
using PasswordBank.UI;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PasswordBank;

internal partial class Program
{
    /// <summary>
    /// [ACTION] Implements the procedure for creating a credentials database from scratch,<br/>
    /// triggered when the application doesn't detect a database at startup.<br/>
    /// Performs the following steps:<br/>
    ///     1. Prompts the user to select a master password (twice for confirmation)<br/>
    ///     1b. If the provided passwords do not match, go back to 1.
    ///     2. Executes the Database.Create() routine, reporting errors or success
    ///     3. Waits for user confirmation before returning
    /// </summary>
    /// <returns>A boolean value indicating whether the action was successful or not.</returns>
    internal static bool CreateDatabase()
    {
        // Introduction
        AnsiConsole.MarkupLine($"""
            Welcome to [{ColorPalette.PRIMARY}]PasswordBank[/]!

            Your credentials will be stored in a strongly encrypted database,
            accessible exclusively via your secret [{ColorPalette.SECONDARY}]master password[/].

            """);

        // Repeat the following block until the user provides matching passwords
        ConsoleHelper.SaveCheckpoint();
        while (true)
        {
            using SecretString masterPassword = SecretPrompt<MasterPasswordValidator>(
                $"Choose your [{ColorPalette.SECONDARY}]master password[/]:"
                );

            using SecretString confirmPassword = SecretPrompt<BasicValidator>(
                $"Confirm your [{ColorPalette.SECONDARY}]master password[/]:"
                );

            if (masterPassword.ContentEquals(confirmPassword))
            {
                bool result;
                try
                {
                    // NOTE: do not store the database object because we don't want to keep
                    //  an open connection while we're on the application main menu (unauthenticated)
                    Database.Create(masterPassword).Dispose();

                    AnsiConsole.WriteLine();
                    AnsiConsole.MarkupLine($"[{ColorPalette.SUCCESS}]Successfully created credentials database![/]");
                    result = true;
                }
                catch (Exception e)
                {
                    AnsiConsole.WriteLine();
                    AnsiConsole.MarkupLine($"[{ColorPalette.ERROR}]Failed to create credentials database![/]");
                    result = false;

                #if DEBUG   // in Debug mode, print the whole exception trace
                    AnsiConsole.WriteException(e, Styles.EXCEPTION);
                #elif RELEASE   // in Release mode, print only a short summary of the error
                    AnsiConsole.MarkupLineInterpolated($"[{ColorPalette.ERROR}][[ERROR]] {e.Message}[/]");
                #endif
                }

                // Remove secrets from memory immediately
                masterPassword.Zeroise();
                confirmPassword.Zeroise();

                ContinuationPrompt();
                ConsoleHelper.DeleteCheckpoint();
                return result;
            }
            else
            {
                // Remove secrets from memory immediately
                masterPassword.Zeroise();
                confirmPassword.Zeroise();

                AnsiConsole.WriteLine();
                AnsiConsole.MarkupLine($"[{ColorPalette.ERROR}]The provided passwords do not match, please retry.[/]");

                ContinuationPrompt();
                ConsoleHelper.RestoreCheckpoint();
            }
        }
    }


    /// <summary>
    /// [ACTION] Implements the procedure for changing the master password of the database.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Prompts the user for the new master password (twice for confirmation)<br/>
    ///     3. Executes the ChangePassword() routine on the database, reporting errors or success<br/>
    ///     3b. While ChangePassword() executes, plays a spinner animation in the console
    /// </summary>
    internal static void ChangeMasterPassword()
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]CHANGE MASTER PASSWORD[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        using SecretString currentPassword = inputPassword;

        if (database is null)
            return;

        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL_LIGHT}]Your [{ColorPalette.SECONDARY}]master password[/] [bold]must[/] satisfy these requirements:
             * Is at least 12 characters long
             * Contains at least 1 lowercase letter
             * Contains at least 1 uppercase letter
             * Contains at least 1 digit character
             * Contains at least 1 symbol character
            [/]
            """);

        using SecretString newPassword = SecretPrompt<MasterPasswordValidator>(
            $"Choose your new [{ColorPalette.SECONDARY}]master password[/]:"
            );

        using SecretString confirmPassword = SecretPrompt<BasicValidator>(
            $"Confirm your new [{ColorPalette.SECONDARY}]master password[/]:"
            );

        if (newPassword.ContentEquals(confirmPassword))
        {
            bool updateSuccessful = false;
            AnsiConsole.Status()
                .Spinner(Spinner.Known.Ascii)
                .SpinnerStyle(new Style(ColorPalette.NEUTRAL_LIGHT))
                .Start($"[{ColorPalette.NEUTRAL_LIGHT}]Re-encrypting database with new master password...[/]", ctx =>
                {
                    // Update the master password in the database (re-encrypt all data)
                    updateSuccessful = database.ChangePassword(currentPassword, newPassword);
                });

            if (updateSuccessful)
                AnsiConsole.MarkupLine($"\n[{ColorPalette.SUCCESS}]Successfully updated master password![/]");
            else AnsiConsole.MarkupLine($"\n[{ColorPalette.ERROR}]Failed to update the master password![/]");
        }
        else
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"[{ColorPalette.ERROR}]The provided passwords do not match, aborting.[/] ");
        }
    }


    /// <summary>
    /// [ACTION] Implements the procedure for retrieving the credentials stored in the database.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Loads the list of all credentials from the database (using the GetCredentials() API)
    /// </summary>
    /// <returns>The list of credentials retrieved from the database.</returns>
    internal static List<EncryptedCredential>? ListCredentials()
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]LIST CREDENTIAL RECORDS[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        inputPassword.Zeroise();  // not used by this method

        if (database is null)
            return null;

        // Retrieve the list of credentials from the database
        return database.GetCredentials();
    }


    /// <summary>
    /// [ACTION] Implements the procedure for searching credentials in the database matching with user input.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Prompts the user to input the search string<br/>
    ///     3. Executes the Search() procedure on the database, retrieving the list of all matches
    /// </summary>
    /// <returns>The list of credentials from the database that match the user's search criteria.</returns>
    internal static List<EncryptedCredential>? SearchCredentials()
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]SEARCH CREDENTIAL RECORDS[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        inputPassword.Zeroise();  // not used by this method

        if (database is null)
            return null;

        AnsiConsole.Markup($"[{ColorPalette.NEUTRAL}]Tip: [/]");
        AnsiConsole.Markup($"[{ColorPalette.NEUTRAL_LIGHT}]You can find credential records even when your search query is not an exact match.[/]\n");
        AnsiConsole.WriteLine();

        // Get the search string from user input
        string searchString = PlaintextPrompt<BasicValidator>(
            new TextPrompt<string>($"[{ColorPalette.SECONDARY}]Search[/] for:")
                .ClearOnFinish(true)
            );

        // Retrieve the list of credentials from the database
        return database.Search(searchString);
    }


    /// <summary>
    /// [ACTION] Implements gathering and grouping of credential records based on their email address.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Loads the list of all credentials from the database (using the GetCredentials() API)<br/>
    ///     3. Separates credentials into groups based on their email address
    /// </summary>
    /// <returns>A dictionary with credentials grouped by their email address, or "No email address".</returns>
    internal static Dictionary<string, List<EncryptedCredential>>? GroupCredentialsByEmail()
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]GROUP CREDENTIAL RECORDS (BY EMAIL)[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        inputPassword.Zeroise();  // not used by this method

        if (database is null)
            return null;

        // Retrieve the list of credentials from the database
        List<EncryptedCredential> credentials = database.GetCredentials();

        // Group credentials by their email address
        Dictionary<string, List<EncryptedCredential>> credentialGroups = [];

        foreach (EncryptedCredential credential in credentials)
        {
            string key = string.IsNullOrEmpty(credential.EmailAddress)
                ? "No email address"
                : credential.EmailAddress;

            ref var group = ref System.Runtime.InteropServices.CollectionsMarshal
                .GetValueRefOrAddDefault(credentialGroups, key, out _);

            group ??= [];
            group.Add(credential);
        }
        return credentialGroups;
    }


    /// <summary>
    /// [ACTION] Implements the procedure for displaying the information of a credential record.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Generates decryption key from the master password and the salt in the database<br/>
    ///     3. Decrypts the credential record that needs to be displayed<br/>
    ///     4. Prints the credential information (plaintext) nicely formatted in a Spectre.Console table
    /// </summary>
    /// <param name="credential">The encrypted credential record that must be displayed to the user.</param>
    internal static void ViewCredential(EncryptedCredential credential)
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]VIEW CREDENTIAL RECORD[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        using SecretString masterPassword = inputPassword;

        if (database is null)
            return;

        // Decrypt the credential record in-memory
        KeyGenerator keygen = database.GetKeyGenerator();
        using PlaintextCredential plaintextCredential = credential.Decrypt(keygen, masterPassword);

        // Use dedicated variables for better clarity in the code below
        string identifier = plaintextCredential.Name;
        string? email = plaintextCredential.EmailAddress;
        string? username = plaintextCredential.Username;
        SecretString password = plaintextCredential.Password;

        // Build Spectre.Console renderable segments from these strings in order to measure them
        // NOTE: for passwords, we assume that there are no UTF-16 special characters
        Segment identifierSegment = new(Markup.Escape(identifier));
        Segment emailAddressSegment = string.IsNullOrEmpty(email) ? new("N/A", new Style(ColorPalette.NEUTRAL)) : new (Markup.Escape(email!));
        Segment usernameSegment = string.IsNullOrEmpty(username) ? new("N/A", new Style(ColorPalette.NEUTRAL)) : new(Markup.Escape(username!));
        Segment passwordSegment = new(new string('*', password.GetLength()) /* just reserve the space */);

        // Compute the size of the table rows and columns
        const int border = 1;
        const int padding = 1;
        const int firstColumnWidth = 13;
        int secondColumnMaxWidth = int.Max(Console.WindowWidth - firstColumnWidth - 3 * border - 4 * padding, 1);
        int secondColumnWidth = int.Max(
            int.Min(secondColumnMaxWidth, int.Max(identifierSegment.CellCount(), emailAddressSegment.CellCount())),
            int.Min(secondColumnMaxWidth, int.Max(usernameSegment.CellCount(), passwordSegment.CellCount()))
        );
        int identifierRowHeight = int.Max(1, (identifierSegment.CellCount() + (secondColumnWidth - 1)) / secondColumnWidth);
        int emailAddressRowHeight = int.Max(1, (emailAddressSegment.CellCount() + (secondColumnWidth - 1)) / secondColumnWidth);
        int usernameRowHeight = int.Max(1, (usernameSegment.CellCount() + (secondColumnWidth - 1)) / secondColumnWidth);
        int passwordRowHeight = int.Max(1, (passwordSegment.CellCount() + (secondColumnWidth - 1)) / secondColumnWidth);

        // Display credential information in a table
        Table table = new();
        table.Title($"[{ColorPalette.PRIMARY} bold]Credential Information[/]");
        table.Border(TableBorder.Heavy);
        table.AddColumn("Key", c => { c.Width(firstColumnWidth); c.PadLeft(padding); c.PadRight(padding); c.Alignment(Justify.Right); });
        table.AddColumn("Value", c => { c.Width(secondColumnWidth); c.PadLeft(padding); c.PadRight(padding); c.Alignment(Justify.Center); });
        table.AddRow($"[{ColorPalette.SECONDARY}]Identifier[/]", Markup.Escape(identifier));
        table.AddRow($"[{ColorPalette.SECONDARY}]Email Address[/]", string.IsNullOrEmpty(email) ? $"[{ColorPalette.NEUTRAL}]N/A[/]" : Markup.Escape(email!));
        table.AddRow($"[{ColorPalette.SECONDARY}]Username[/]", string.IsNullOrEmpty(username) ? $"[{ColorPalette.NEUTRAL}]N/A[/]" : Markup.Escape(username!));
        table.AddRow($"[{ColorPalette.SECONDARY}]Password[/]", new string('*', password.GetLength()) /* just reserve the space */);
        table.HideHeaders();
        table.ShowRowSeparators();

        // Save position of the top-left corner of the table
        ConsoleHelper.ConsolePosition cursorBeforeTable = new()
        {
            Row = Console.CursorTop,
            Column = Console.CursorLeft
        };

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();

        // Save current cursor position after printing the table
        ConsoleHelper.ConsolePosition cursorAfterTable = new()
        {
            Row = Console.CursorTop,
            Column = Console.CursorLeft
        };

        // Handle multi-line text by printing one line at a time with proper offsets
        int iCharOffset = 0;
        for (int i = 0; i < passwordRowHeight; i++)
        {
            int nLineChars = int.Min(secondColumnWidth, password.GetLength() - iCharOffset);
            int verticalOffset = 1 /* title */ + border /* top */ + (identifierRowHeight + border) 
                + (emailAddressRowHeight + border) + (usernameRowHeight + border) + i /* current line */;
            int horizontalOffset = border /* left */ + (firstColumnWidth + 2 * padding) + border /* middle */
                + (secondColumnWidth + 2 * padding - nLineChars + 1) / 2 /* center-aligned */;

            // Move the cursor to the cell where we're going to write
            AnsiConsole.Cursor.SetPosition(
                cursorBeforeTable.Column + horizontalOffset + 1,
                cursorBeforeTable.Row + verticalOffset + 1
                );

            // Write characters one-by-one into the table cell (to avoid going through a string)
            for (int j = 0; j < nLineChars; j++)
                AnsiConsole.Write(password.GetData()[iCharOffset + j]);

            iCharOffset += nLineChars;
        }

        // Reset to the original cursor position
        AnsiConsole.Cursor.SetPosition(cursorAfterTable.Column + 1, cursorAfterTable.Row + 1);
    }


    /// <summary>
    /// [ACTION] Implements the procedure for adding a new credential record to the database.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Prompts the user to provide the credential information (Name, EmailAddress, Username, Password)<br/>
    ///     3. Generates encryption key from the master password and the salt in the database<br/>
    ///     4. Encrypts the credential record that needs to be stored in the database<br/>
    ///     5. Executes the Insert() procedure on the database, reporting errors or success<br/>
    /// </summary>
    internal static void AddCredential()
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]ADD CREDENTIAL RECORD[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        using SecretString masterPassword = inputPassword;

        if (database is null)
            return;

        AnsiConsole.WriteLine("Please insert the requested credential information:");
        AnsiConsole.WriteLine();

        using PlaintextCredential plaintextCredential = new()
        {
            Name = PlaintextPrompt<IdentifierValidator>(
                new TextPrompt<string>($"[{ColorPalette.SECONDARY}] - Identifier:[/]")
                    .ClearOnFinish(false),
                new ValidationContext(database)
            ),
            EmailAddress = PlaintextPrompt<EmailAddressValidator>(
                new TextPrompt<string>($"[{ColorPalette.SECONDARY}] - Email Address:[/] [{ColorPalette.NEUTRAL}](optional)[/]")
                    .AllowEmpty()
                    .ClearOnFinish(false)
            ),
            Username = PlaintextPrompt<BasicValidator>(
                new TextPrompt<string>($"[{ColorPalette.SECONDARY}] - Username:[/] [{ColorPalette.NEUTRAL}](optional)[/]")
                    .AllowEmpty()
                    .ClearOnFinish(false)
            ),
            Password = SecretPrompt<PasswordValidator>($"[{ColorPalette.SECONDARY}] - Password:[/]")
        };
        // Encrypt the account information before adding it to the database
        KeyGenerator keygen = database.GetKeyGenerator();
        EncryptedCredential encryptedCredential = plaintextCredential.Encrypt(keygen, masterPassword);

        // Remove secrets from memory immediately
        plaintextCredential.Password.Zeroise();

        if (database.Insert(masterPassword, encryptedCredential))
            AnsiConsole.MarkupLine($"\n[{ColorPalette.SUCCESS}]Successfully added credential record to the database![/]");
        else AnsiConsole.MarkupLine($"\n[{ColorPalette.ERROR}]Failed to add the credential record to the database![/]");
    }


    /// <summary>
    /// [ACTION] Implements the procedure for editing the information of a credential record in the database.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Generates decryption key from the master password and the salt in the database<br/>
    ///     3. Decrypts the credential record that needs to be edited<br/>
    ///     4. Prompts the user to update the credential information (Name, EmailAddress, Username, Password)<br/>
    ///     5. Encrypts the updated credential record that needs to be stored in the database<br/>
    ///     6. Executes the Update() procedure on the database, reporting errors or success<br/>
    ///     7. If successful, it also updates the content of the credential record passed as input argument<br/>
    /// </summary>
    /// <param name="credential">The credential record that will be edited by the user.</param>
    internal static void EditCredential(EncryptedCredential credential)
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]EDIT CREDENTIAL RECORD[/]
            """);

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        using SecretString masterPassword = inputPassword;

        if (database is null)
            return;

        AnsiConsole.WriteLine("Please provide the updated credential information:");
        AnsiConsole.WriteLine();

        // Decrypt the previous credential information to use as default values
        KeyGenerator keygen = database.GetKeyGenerator();
        using PlaintextCredential plaintextCredential = credential.Decrypt(keygen, masterPassword);

        plaintextCredential.Name = PlaintextPrompt<IdentifierValidator>(
            new TextPrompt<string>($"[{ColorPalette.SECONDARY}] - Identifier:[/]")
                .DefaultValue(plaintextCredential.Name)
                .EditableDefaultValue(true)
                .HideDefaultValue()
                .ClearOnFinish(false),
            new ValidationContext(database, plaintextCredential.Name)
            );

        plaintextCredential.EmailAddress = PlaintextPrompt<EmailAddressValidator>(
            new TextPrompt<string>($"[{ColorPalette.SECONDARY}] - Email Address:[/] [{ColorPalette.NEUTRAL}](optional)[/]")
                .DefaultValue(plaintextCredential.EmailAddress ?? string.Empty)
                .EditableDefaultValue(true)
                .HideDefaultValue()
                .AllowEmpty()
                .ClearOnFinish(false)
            );

        plaintextCredential.Username = PlaintextPrompt<BasicValidator>(
            new TextPrompt<string>($"[{ColorPalette.SECONDARY}] - Username:[/] [{ColorPalette.NEUTRAL}](optional)[/]")
                .DefaultValue(plaintextCredential.Username ?? string.Empty)
                .EditableDefaultValue(true)
                .HideDefaultValue()
                .AllowEmpty()
                .ClearOnFinish(false)
            );

        plaintextCredential.Password = SecretPrompt<PasswordValidator>(
            $"[{ColorPalette.SECONDARY}] - Password:[/]", plaintextCredential.Password
            );

        // Encrypt the account information before writing it to the database
        EncryptedCredential updatedCredential = plaintextCredential.Encrypt(keygen, masterPassword);

        // Remove secrets from memory immediately
        plaintextCredential.Password.Zeroise();

        // Update the database and the in-memory record as well
        if (database.Update(masterPassword, credential, updatedCredential) && credential.Set(updatedCredential))
            AnsiConsole.MarkupLine($"\n[{ColorPalette.SUCCESS}]Successfully updated credential record![/]");
        else AnsiConsole.MarkupLine($"\n[{ColorPalette.ERROR}]Failed to update the credential record![/]");
    }


    /// <summary>
    /// [ACTION] Implements the procedure for deleting a credential record from the database.<br/>
    /// Performs the following steps:<br/>
    ///     1. Authenticates the user and connects to the database<br/>
    ///     2. Executes the Remove() procedure on the database, reporting errors or success<br/>
    /// </summary>
    /// <param name="credential">The credential record that must be removed from the database.</param>
    /// <param name="credentials">A list of credentials from which the entry must be removed, if deletion is successful.</param>
    internal static void DeleteCredential(EncryptedCredential credential, List<EncryptedCredential>? credentials)
    {
        // Action title
        AnsiConsole.MarkupLine($"""
            [{ColorPalette.NEUTRAL}]>> OPERATION[/] [{ColorPalette.PRIMARY}]DELETE CREDENTIAL RECORD[/]
            """);

        if (credentials != null && !credentials.Contains(credential))
            throw new ArgumentException(
                "The provided credentials list must contain the credential record to delete.",
                nameof(credentials));

        using Database? database = AuthenticationPrompt(out SecretString inputPassword);
        using SecretString masterPassword = inputPassword;

        if (database is null)
            return;

        // Remove the credential both the database and from the in-memory list
        if (database.Remove(masterPassword, credential) && (credentials?.Remove(credential) ?? true))
            AnsiConsole.MarkupLine($"[{ColorPalette.SUCCESS}]Successfully removed credential record from the database![/]");
        else AnsiConsole.MarkupLine($"[{ColorPalette.ERROR}]Failed to remove the credential record from the database[/]");
    }
}

