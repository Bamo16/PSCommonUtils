filter Invoke-Ffmpeg
{
    $PipeInput = $MyInvocation.ExpectingInput ? "$_" : $null
    Invoke-CliTool -Name 'ffmpeg' -ArgumentList $args -PrependArguments '-hide_banner' -PipelineInput $PipeInput
}
