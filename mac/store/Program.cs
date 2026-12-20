using Luxi;

if (args.Length != 3 || ChromeStorePackage.ParseListing(args[0]) is not { } id) return 2;
try
{
    await ChromeStorePackage.DownloadAndExtract(id, args[1], args[2]);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
