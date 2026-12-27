return await new Cli(new RunnerPaths(Environment.GetEnvironmentVariable("DEV_RUNNER_HOME")), Console.Out).Run(args);
