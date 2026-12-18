# IskolarTunes NUnit tests

Open [IskolarTunes.NUnit.slnx](../IskolarTunes.NUnit.slnx) to run the 30 NUnit cases on their own. This solution includes the web application and the NUnit project. The [main solution](../../IskolarTunes.slnx) also includes the existing xUnit suite.

## Visual Studio Community

1. Open the NUnit solution with the .NET 11 SDK installed. Allow NuGet to restore the test adapter and other packages.
2. Select **Debug** and choose **Build → Build Solution**.
3. Choose **Test → Test Explorer** and select **Run All**. If you opened the main solution, group tests by project and run **IskolarTunes.NUnit.Tests**.
4. For Section VII, capture the project name, results and counts in Test Explorer. Expand a case to show its inputs. Record the observed outcome of each run.

The tests reference the application project directly. They use fixed dates and in-memory objects. You can run them without launching the website, connecting to SQL Server or signing into Azure.

## Coverage

| Feature | Cases | Rules checked |
| --- | ---: | --- |
| Studio | 7 | Genre limits, invalid selections, missing audio and rights confirmation |
| Track discovery | 6 | Visibility, direct links, active takedowns and archived releases |
| Campus Pulse | 4 | Voting thresholds, grouped votes, published shares and tied moods |
| Musical Time Capsule | 7 | Manila midnight, leap day and the ten-year limit |
| Tugtog Together | 6 | Project ownership, project status and application status |

Each test follows Arrange, Act, Assert. In the Studio tests, for example, the service must accept five distinct genres and return the genre limit message for six. Rejecting six genres counts as a pass when the expected validation message is returned.

## Command line

From the repository root, run the NUnit solution and save a Visual Studio test results file.

```sh
dotnet test tests/IskolarTunes.NUnit.slnx -c Debug --logger "trx;LogFileName=IskolarTunes-NUnit.trx"
```

The results file appears in `tests/IskolarTunes.NUnit.Tests/TestResults/`. Use separate functional tests for browser workflows and screenshots of the running application.
