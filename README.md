# Maestro Client

_maestro-client_ is [maestro's](https://github.com/topfreegames/maestro) framework that should be included in game rooms.

## Dependencies

* C++11 or newer for building
* [CMake](https://cmake.org)
* [Conan](https://conan.io/)
* [Boost](http://www.boost.org/)
* [restclient-cpp](https://github.com/mrtazz/restclient-cpp) (already included in the project)
* [Docker](https://www.docker.com/)

## Installation

1. Install CMake

```sh
# macOS
brew install cmake

# Linux with apt
sudo apt install cmake
```

2. Install Conan

    You'll need [pip](https://pypi.org/project/pip/) - Python package manager. If you're using Python >= v3, you can use `pip3` which installed automatically.

```sh
pip3 install conan
# or 
pip install conan
```

3. Download [Boost v1.63.0](https://www.boost.org/users/history/version_1_63_0.html)

    * For Unix systems, extract the Boost zip to `/usr/local/boost_1_63_0`.
    * Add `BOOST_ROOT` environment variable into your terminal configuration file (`.bashrc`, `.zchrc`...):

    ```sh
    export BOOST_ROOT="/usr/local/boost_1_63_0"
    ```

4. Install Conan dependencies

```sh
make install
# or
conan install . -if _build/conan --update
```

5. And we're done! To build for all targets, run:

```sh
make build-all
```

## Building

You can generate a project using CMake. The library itself depends on Boost format and restclient-cpp, which depends on libcurl. In order to make the build process easier, the lib includes a precompiled restclient-cpp lib (for MacOS and Linux) in the repository.

By passing the variable `CMAKE_PREFIX_PATH`, you can tell CMake where the library is located. For example, building a shared library for MacOS can be done with the following command:

```bash
cmake -H. -B_builds/mac                              \ # output build artifacts to _builds/mac
      -DCMAKE_BUILD_TYPE=Release                     \ # release build
      -DCMAKE_PREFIX_PATH=../deps/restclient-cpp/mac \ # restclient-cpp location in relation to the build folder

cmake --build _builds/mac # build the project
```

The previous command will try to find Boost and libcurl on your system. In order to build the library without shared dependencies (outside of things like `libc++`) you can install curl using `conan`. The process should be something like the following:

```bash
# install dependencies in the _builds/mac folder
conan install . -if _builds/mac

cmake -H. -B_builds/mac -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH=../deps/restclient-cpp/mac
cmake --build _builds/mac
```

You can then check this using `otool` on MacOS or `ldd` if built for Linux:

```bash
otool -L _builds/mac/lib/libmaestro.dylib

# Outputs
_builds/mac/lib/libmaestro.dylib:
        libmaestro.dylib (compatibility version 0.0.0, current version 0.0.0)
        /System/Library/Frameworks/Cocoa.framework/Versions/A/Cocoa (compatibility version 1.0.0, current version 23.0.0)
        /System/Library/Frameworks/Security.framework/Versions/A/Security (compatibility version 1.0.0, current version 58286.200.222)
        /usr/lib/libc++.1.dylib (compatibility version 1.0.0, current version 400.9.4)
        /usr/lib/libSystem.B.dylib (compatibility version 1.0.0, current version 1252.200.5)
        /System/Library/Frameworks/CoreFoundation.framework/Versions/A/CoreFoundation (compatibility version 150.0.0, current version 1555.10.0)

```

The binaries should then be located at `lib/libmaestro-client.dylib` and `bin/example` in the build folder.

The process for building on Linux is the same as the previous one, but you have to point to the correct `restclient-cpp`, changing the path:

```bash
# Building for linux (the conan step is optional)
conan install . -if _builds/linux

cmake -H. -B_builds/linux -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH=../deps/restclient-cpp/linux
cmake --build _builds/linux
```

### Docker image to build for Linux

There's also a docker image available to build the lib and the room-example for linux if you are running OS X for example or simply don't want to install the dependencies to compile or haven't got it to work, use it like that:

```sh
docker run -v $(pwd):/app-src -it quay.io/tfgco/maestro-example-builder:v2.0.0

## inside the container
conan install . -if _builds/linux
cmake -H. -B_builds/linux -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH=../deps/restclient-cpp/linux
cmake --build _builds/linux
```

Building the image for the builder:

```sh
docker build -f Dockerfile-builder -t maestro-example-builder .
```

exit from the container and, as before, if everything went well then, the ouput files should be at at `_builds/linux/lib/libmaestro-client.a` and `_builds/linux/bin/example` but will only work on linux.

### Concurrency stress test

`tests/concurrency/run.sh` builds the library for linux/arm64 in Docker and calls one client from several threads (autoping plus game calls) against a fake Maestro that drops and truncates responses. It should print `PASS`. Set `SANITIZE=address` for an AddressSanitizer build and `DURATION` to change the run length (default 60s).

## Release

Check [RELEASE.md](./RELEASE.md) for instructions

## Integrating Maestro in your game room

### Unity instructions

* Include the files in folder maestro-unity into your Assets folder
* Initialize maestro like: `MaestroClient.Initialize("http://localhost:5000");` Change localhost:5000 for a real maestro api url
* You will have to keep calling the following methods to report the room's status to maestro:
  
| Method            | Description |
| ----------------- | ----------- |
| RoomReady()       | Every time the room is ready to receive new players, e.g. on the init or when a match has just ended |
| RoomOccupied()    | When a match is happenning on this room |
| RoomTerminated()  | When a room is to die (your room must die gracefully, you must catch `SIGKILL` and `SIGTERM` status and only let the room die when `Maestro::RoomTerminated` is called) |
| RoomTerminatind() | This should be the first method you call when the room is to die, it's to be called when a gracefull shutdown will occur |

* You should also call `Ping()` method periodically, so that maestro knows that your room server is alive. Call it for example every 30 seconds after the first RoomReady (on room initialization)

### Standalone .NET instructions

Build the shared native library for the target OS and architecture using the instructions above and CMake 3.30 or newer. On macOS, use `libmaestro.dylib`. The vendored macOS restclient-cpp archive is x64, so an arm64 build needs an arm64 restclient-cpp archive supplied with `-DRC_LIB_LOCATION=/path/to/librestclient-cpp.a`. With CMake 4, add `-DCMAKE_POLICY_VERSION_MINIMUM=3.5` when configuring this repository.

`build_libs.sh` stages Linux x64 and arm64 binaries in `_builds/dotnet/runtimes/<rid>/native/`. Pack requires both `linux-x64/native/libmaestro.so` and `linux-arm64/native/libmaestro.so`. To include Apple Silicon, stage `osx-arm64/native/libmaestro.dylib` as well. Rebuild these assets from the same source revision as the managed wrapper so it can release native strings.

Linux runtime images need `libcurl.so.4`. For example, Ubuntu 24.04 images such as `mcr.microsoft.com/dotnet/aspnet:10.0` can install it with `apt-get update && apt-get install -y --no-install-recommends libcurl4t64`.

```sh
dotnet pack maestro-dotnet/maestro-dotnet.csproj -c Release -o _builds/nuget
dotnet add /path/to/app.csproj package Maestro.DotNet --version 1.0.0-alpha.2 --source "$PWD/_builds/nuget"
```

The managed assembly targets .NET Standard 2.0. Call the same room APIs from a .NET application.

```csharp
MaestroClient.Initialize("http://localhost:5000", scheduler: "my-scheduler", id: "my-room", autoPing: false);
if (!MaestroClient.TryPing(MaestroClient.Status.Ready, runningMatches: 0))
    throw new InvalidOperationException("Maestro did not acknowledge room readiness.");
```

Supply both the scheduler and room ID, or omit both to read `MAESTRO_SCHEDULER_NAME` and `MAESTRO_ROOM_ID` from the process environment. Invalid startup settings raise an exception and can be corrected before retrying. Pass `autoPing: false` if your host calls `MaestroClient.Ping()` on its own schedule.

For Maestro-managed rooms, look up the public address at startup and wait for an acknowledged `Ready` ping with zero matches. Allow a short delay for validation-room removal before subscribing to NATS. Send `Occupied` as soon as a battle is running and include the current battle count in every ping. Use the .NET host's shutdown lifecycle to send `Terminating` while the room drains. The standalone package rejects the Unity-specific `onTerminatingFunction` parameter so the host keeps ownership of SIGTERM.

Run the integration check against a local native build with the .NET 10 SDK.

```sh
dotnet run --project tests/maestro-dotnet -p:MaestroNativeLibrary="$PWD/_builds/mac/lib/libmaestro.dylib"
dotnet run --project tests/maestro-dotnet -p:MaestroNativeLibrary="$PWD/_builds/mac/lib/libmaestro.dylib" -- --auto-ping
```

### C++ instructions

* Same as unity, using the C++ sources inside cpplib directly or compiling the shared library with the instructions above.

## Release Map

* ### Milestone 1

* [ ] maestro-client
  * [ ] docs
  * [x] fake http server
  * [x] configuration (maestro url / ping interval)
  * [x] http client
  * [x] polling to retrieve (host / port)
  * [ ] deal with connection errors
  * [x] catch sigterm/sigkill and handle graceful shutdown
  * [x] unity support
  * [ ] tests
  * [x] error handling
