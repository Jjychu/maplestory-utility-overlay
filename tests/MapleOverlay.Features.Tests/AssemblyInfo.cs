// One test at a time, as in the App tests. Several settings-page tests build WPF controls, each on its own STA thread; xUnit
// would otherwise run them at once, which the app never does (it has one UI thread), and in CI three of them once waited on
// each other for good (the test host was killed after the 2 minute hang timeout).
[assembly: CollectionBehavior(DisableTestParallelization = true)]
