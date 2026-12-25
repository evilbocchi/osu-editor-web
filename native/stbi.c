// Implements the native half of the StbiSharp package, which only ships desktop and mobile binaries.
// The file name matters: it is the library name StbiSharp's P/Invokes resolve against.
#include <stdint.h>

#define STB_IMAGE_IMPLEMENTATION
#define STBI_NO_STDIO
#define STBI_NO_HDR
#define STBI_NO_LINEAR
#include "third_party/stb_image.h"

int LoadFromMemoryIntoBuffer(const uint8_t* data, int64_t length, int desired_channels, uint8_t* destination)
{
    int width, height, channels;
    uint8_t* pixels = stbi_load_from_memory(data, (int)length, &width, &height, &channels, desired_channels);
    if (!pixels)
        return 0;
    memcpy(destination, pixels, (size_t)width * height * (desired_channels ? desired_channels : channels));
    stbi_image_free(pixels);
    return 1;
}

uint8_t* LoadFromMemory(const uint8_t* data, int64_t length, int* width, int* height, int* channels, int desired_channels)
{
    return stbi_load_from_memory(data, (int)length, width, height, channels, desired_channels);
}

int InfoFromMemory(const uint8_t* data, int64_t length, int* width, int* height, int* channels)
{
    return stbi_info_from_memory(data, (int)length, width, height, channels);
}

void SetFlipVerticallyOnLoad(int flip) { stbi_set_flip_vertically_on_load(flip); }
void Free(void* data) { stbi_image_free(data); }
const char* FailureReason(void) { return stbi_failure_reason(); }

// The float variants are never used by osu!framework, but the P/Invoke table references every declaration.
int LoadFFromMemoryIntoBuffer(const uint8_t* data, int64_t length, int desired_channels, float* destination) { return 0; }
float* LoadFFromMemory(const uint8_t* data, int64_t length, int* width, int* height, int* channels, int desired_channels) { return 0; }
int IsHdrFromMemory(const uint8_t* data, int64_t length) { return 0; }
