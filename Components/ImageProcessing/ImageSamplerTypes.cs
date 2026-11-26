using System;

namespace Pitta
{
    public enum SamplingChannel
    {
        RGB = 0,
        R = 1,
        G = 2,
        B = 3,
        RGBA = 4,
        A = 5,
        Monochrome = 6
    }

    public enum SamplingFilter
    {
        None = 0,
        Bilinear = 1,
        Bicubic = 2
    }
}
