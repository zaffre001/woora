// figure <in.png> <mask.png>: the mask of the figure, as macOS lifts it from a picture (macOS 14 or later)
import CoreImage
import Foundation
import Vision

let files = CommandLine.arguments
let picture = VNImageRequestHandler(url: URL(fileURLWithPath: files[1]))
let request = VNGenerateForegroundInstanceMaskRequest()
try picture.perform([request])
guard let found = request.results?.first else { exit(2) }
let mask = CIImage(cvPixelBuffer: try found.generateScaledMaskForImage(forInstances: found.allInstances, from: picture))
try CIContext().writePNGRepresentation(of: mask, to: URL(fileURLWithPath: files[2]), format: .L8, colorSpace: CGColorSpaceCreateDeviceGray())
