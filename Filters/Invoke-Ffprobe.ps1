filter Invoke-Ffprobe
{
    $PipeInput = $MyInvocation.ExpectingInput ? "$_" : $null
    Invoke-CliTool -Name 'ffprobe' -ArgumentList $args -PrependArguments '-hide_banner' -PipelineInput $PipeInput
}
